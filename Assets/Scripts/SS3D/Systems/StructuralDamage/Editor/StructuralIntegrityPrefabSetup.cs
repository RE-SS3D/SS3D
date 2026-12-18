#if UNITY_EDITOR
using SS3D.Systems.Examine;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage.Editor
{
    /// <summary>
    /// Adds <see cref="StructuralIntegrityPresenter"/> and swaps SimpleExaminable →
    /// StructuralIntegrityExaminable on wall/window prefabs that bake PlacedTileObject.
    /// </summary>
    public static class StructuralIntegrityPrefabSetup
    {
        private const string WindLightClip = "Assets/Art/Sound/World/Ambience/Air/WindLight.wav";

        private static readonly string[] PrefabPaths =
        {
            "Assets/Content/WorldObjects/Structures/Walls/SteelWall.prefab",
            "Assets/Content/WorldObjects/Structures/Walls/SteelWallReinforced.prefab",
            "Assets/Content/WorldObjects/Structures/Walls/SteelWindow.prefab",
            "Assets/Content/WorldObjects/Structures/Walls/SteelWindowReinforced.prefab",
            "Assets/Content/WorldObjects/Structures/Walls/SteelGirder.prefab",
            "Assets/Content/WorldObjects/Furniture/Generic/Surfaces/Tables/TableSteel.prefab",
            "Assets/Content/WorldObjects/Furniture/Generic/Surfaces/Tables/TableWood.prefab",
            "Assets/Content/WorldObjects/Furniture/Generic/Surfaces/Tables/TableGlass.prefab",
            "Assets/Content/WorldObjects/Structures/Doors/CivillianAirlock.prefab",
            "Assets/Content/WorldObjects/Structures/Doors/SecurityAirlock.prefab",
        };

        private const string FurnitureTileFolder = "Assets/Content/Data/TileMap/Resources/Furniture";

        /// <summary>BatchMode: <c>-executeMethod SS3D.Systems.StructuralDamage.Editor.StructuralIntegrityPrefabSetup.SetupBatch</c>
        /// Prefer <see cref="StructuralDamageContentPrefabRecipes.RunAllBatch"/> for domain re-runs.</summary>
        public static void SetupBatch()
        {
            int updated = SetupAll();
            Debug.Log($"[StructuralIntegrityPrefabSetup] Updated {updated} prefabs.");
            if (Application.isBatchMode)
                EditorApplication.Exit(updated > 0 ? 0 : 1);
        }

        public static int SetupFloors()
        {
            UnityEditor.Localization.StringTableCollection collection = UnityEditor.Localization.LocalizationEditorSettings.GetStringTableCollection("Examine");
            if (collection != null && collection.GetTable(new UnityEngine.Localization.LocaleIdentifier("en")) is UnityEngine.Localization.Tables.StringTable table)
            {
                table.AddEntry(ExamineStructuralIntegrityKeys.FracturedFloor, ExamineStructuralIntegrityKeys.FracturedFloorFallback);
                table.AddEntry(ExamineStructuralIntegrityKeys.DamagedPlating, ExamineStructuralIntegrityKeys.DamagedPlatingFallback);
                // Construction next-step lines (2026-11_construction-mvp1); the examinable is the same component.
                foreach ((string key, string english) in ExamineConstructionKeys.All)
                    table.AddEntry(key, english);
                EditorUtility.SetDirty(table);
                EditorUtility.SetDirty(table.SharedData);
            }
            int updated = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new string[] { "Assets/Content/WorldObjects/Structures/Floors" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab.GetComponent<PlacedTileObject>() != null && SetupPrefab(path, null)) updated++;
            }
            AssetDatabase.SaveAssets();
            return updated;
        }

        public static int SetupAll()
        {
            AudioClip hiss = AssetDatabase.LoadAssetAtPath<AudioClip>(WindLightClip);
            int updated = SetupFloors();
            for (int i = 0; i < PrefabPaths.Length; i++)
            {
                if (SetupPrefab(PrefabPaths[i], hiss))
                    updated++;
            }

            // Every furniture object takes damage unless its asset says indestructible (TileObjectDamageAuditTests).
            foreach (string guid in AssetDatabase.FindAssets("t:TileObjectSo", new string[] { FurnitureTileFolder }))
            {
                if (SetupFurniture(AssetDatabase.LoadAssetAtPath<TileObjectSo>(AssetDatabase.GUIDToAssetPath(guid))))
                    updated++;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return updated;
        }

        /// <summary>
        /// Gives one furniture-layer tile object its damage path: structural damage on the asset and the integrity
        /// presenter on its prefab, unless it is indestructible or carries its own <see cref="BreakableDevice"/>.
        /// True when its prefab changed. Other domain recipes call it for the furniture they add.
        /// </summary>
        public static bool SetupFurniture(TileObjectSo so)
        {
            if (so == null || !FurnitureStacking.IsFurnitureLayer(so.layer))
                return false;
            string prefabPath = so.PrefabAsset != null ? AssetDatabase.GUIDToAssetPath(so.PrefabAsset.Id) : null;
            GameObject prefabAsset = string.IsNullOrEmpty(prefabPath) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            bool ownDevice = prefabAsset != null && prefabAsset.GetComponentInChildren<BreakableDevice>(true) != null;
            bool structural = !so.indestructible && !ownDevice;
            if (so.structuralDamageEnabled != structural)
            {
                so.structuralDamageEnabled = structural;
                EditorUtility.SetDirty(so);
            }
            if (!structural || StructuralIntegrityRules.IsSupportedTable(so))
                return false;
            if (string.IsNullOrEmpty(prefabPath))
            {
                Debug.LogError($"[StructuralIntegrityPrefabSetup] No prefab for {AssetDatabase.GetAssetPath(so)}");
                return false;
            }
            return SetupPrefab(prefabPath, null);
        }

        private static bool SetupPrefab(string path, AudioClip hiss)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            if (root == null)
            {
                Debug.LogError($"[StructuralIntegrityPrefabSetup] Missing {path}");
                return false;
            }

            try
            {
                if (!root.TryGetComponent(out PlacedTileObject _))
                {
                    Debug.LogWarning($"[StructuralIntegrityPrefabSetup] Skip (no PlacedTileObject): {path}");
                    return false;
                }

                bool changed = false;

                if (!root.TryGetComponent(out StructuralIntegrityPresenter presenter))
                {
                    presenter = root.AddComponent<StructuralIntegrityPresenter>();
                    changed = true;
                }

                SerializedObject presenterSo = new SerializedObject(presenter);
                SerializedProperty clipProp = presenterSo.FindProperty("_crackedHiss");
                if (path.Contains("/Walls/") && clipProp != null && clipProp.objectReferenceValue == null && hiss != null)
                {
                    clipProp.objectReferenceValue = hiss;
                    presenterSo.ApplyModifiedPropertiesWithoutUndo();
                    changed = true;
                }

                if (EnsureStructuralExaminable(root))
                    changed = true;

                if (changed)
                    PrefabUtility.SaveAsPrefabAsset(root, path);

                return changed;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static bool EnsureStructuralExaminable(GameObject root)
        {
            if (root.TryGetComponent(out StructuralIntegrityExaminable _))
                return false;

            // Keep a specialised examinable (a tank's contents) and leave unselectable props (the cargo pad) unselectable:
            // swapping in ours would add a second Selectable or an empty examine.
            bool simpleOnRoot = root.TryGetComponent(out SimpleExaminable existing) && existing.GetType() == typeof(SimpleExaminable);
            if (!simpleOnRoot && (root.GetComponentInChildren<ExaminableBase>(true) != null
                || !root.TryGetComponent(out SS3D.Systems.Selection.Selectable _)))
                return false;

            ExamineData data = null;
            if (root.TryGetComponent(out SimpleExaminable simple))
            {
                SerializedObject simpleSo = new SerializedObject(simple);
                SerializedProperty keyProp = simpleSo.FindProperty("key");
                if (keyProp != null)
                    data = keyProp.objectReferenceValue as ExamineData;

                Object.DestroyImmediate(simple, true);
            }

            StructuralIntegrityExaminable examinable = root.AddComponent<StructuralIntegrityExaminable>();
            if (data != null)
            {
                SerializedObject examinableSo = new SerializedObject(examinable);
                SerializedProperty keyProp = examinableSo.FindProperty("key");
                if (keyProp != null)
                {
                    keyProp.objectReferenceValue = data;
                    examinableSo.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            return true;
        }
    }
}
#endif
