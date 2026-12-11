#if UNITY_EDITOR
using FishNet.Object;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture;
using SS3D.Systems.Tile;
using System.IO;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.StructuralDamage.Editor
{
    /// <summary>
    /// Builds the external airlock, the heavy door between the station and space: the secure airlock, opened only through
    /// the Open interaction (<c>AirLockOpener._opensOnApproach</c> off) and closing on its own after
    /// <see cref="AutoCloseDelay"/>, once the doorway is clear. The prefab file is copied over the old one, so its GUID
    /// (and with it every map) holds; run <c>PaperPrefabSetup.SetupDoorMounts</c> after it for the note mounts. It borrowed the firelock's model until 2026-12-10. Tier B recipe, no MenuItem:
    /// <c>-executeMethod SS3D.Systems.StructuralDamage.Editor.ExternalAirlockSetup.RunBatch</c> or call <see cref="Run"/>.
    /// </summary>
    public static class ExternalAirlockSetup
    {
        public const string Name = "ExternalAirlock";
        public const string PrefabPath = AirlockSkinSetup.DoorFolder + Name + ".prefab";
        public const string TilePath = AirlockSkinSetup.TileFolder + "AirlockExternal.asset";
        public const float AutoCloseDelay = 6f;

        private const float LintelWidth = 1.02f;

        private const string SecurePrefab = AirlockSkinSetup.DoorFolder + "SecureAirlock.prefab";
        private const string ExaminePath = "Assets/Content/Data/Examine/String/Structures/Doors/" + Name + ".asset";
        private const string ExamineKey = "structures.doors.external_airlock";
        private const string ReferencePath = "Assets/Content/Data/ObjectAssetReferences/" + Name + ".asset";
        private const string ItemsDatabase = "Assets/Content/Data/Databases/Items.asset";
        private const string ItemsDatabaseGuid = "c2644d7b34e956743a0bc485e7ca5e37";

        public static void Run()
        {
            ExamineData examine = WireExamine();
            BuildPrefab(examine);
            RegisterTile();
            DB.SaveAssets();
        }

        public static void RunBatch()
        {
            Run();
            Debug.Log("[ExternalAirlockSetup] done");
            if (Application.isBatchMode)
                EditorApplication.Exit(0);
        }

        private static void BuildPrefab(ExamineData examine)
        {
            // FishNet's ids belong to this prefab, not to the door it's copied from.
            NetworkObject old = DB.LoadAssetAtPath<GameObject>(PrefabPath).GetComponent<NetworkObject>();
            ushort prefabId = old.PrefabId;
            ulong pathHash = old.AssetPathHash;

            File.Copy(SecurePrefab, PrefabPath, overwrite: true);
            DB.ImportAsset(PrefabPath, ImportAssetOptions.ForceUpdate);

            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                root.name = Name;

                SerializedObject network = new SerializedObject(root.GetComponent<NetworkObject>());
                network.FindProperty("<PrefabId>k__BackingField").uintValue = prefabId;
                network.FindProperty("<AssetPathHash>k__BackingField").ulongValue = pathHash;
                network.ApplyModifiedPropertiesWithoutUndo();

                SerializedObject opener = new SerializedObject(root.GetComponent<AirLockOpener>());
                opener.FindProperty("_opensOnApproach").boolValue = false;
                opener.FindProperty("_autoCloseDelay").floatValue = AutoCloseDelay;
                opener.ApplyModifiedPropertiesWithoutUndo();

                // Room access decides; an unassigned external airlock is public.
                SerializedObject gate = new SerializedObject(root.GetComponent<AirLockAccessGate>());
                gate.FindProperty("_fallbackRequiredAccessBits").ulongValue = 0;
                gate.ApplyModifiedPropertiesWithoutUndo();

                SerializedObject examinable = new SerializedObject(root.GetComponent<StructuralIntegrityExaminable>());
                examinable.FindProperty("key").objectReferenceValue = examine;
                examinable.ApplyModifiedPropertiesWithoutUndo();

                // The secure leaves' colliders reach a few millimetres past the tile; the lintel above covers them.
                BoxCollider lintel = root.transform.Find("Lintel").GetComponent<BoxCollider>();
                lintel.size = new Vector3(LintelWidth, lintel.size.y, lintel.size.z);

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static ExamineData WireExamine()
        {
            const string title = "External Airlock";
            const string description = "A heavy airlock that seals the station off from space. It opens only when someone works it "
                + "by hand, its four leaves folding into the frame, and shuts again on its own once the doorway is clear.";
            StringTableCollection collection = LocalizationEditorSettings.GetStringTableCollection("Examine");
            StringTable table = (StringTable)collection.GetTable(new LocaleIdentifier("en"));
            if (table.GetEntry(ExamineKey + ".name") is { } nameEntry) nameEntry.Value = title; else table.AddEntry(ExamineKey + ".name", title);
            if (table.GetEntry(ExamineKey + ".desc") is { } descEntry) descEntry.Value = description; else table.AddEntry(ExamineKey + ".desc", description);
            EditorUtility.SetDirty(table);
            EditorUtility.SetDirty(table.SharedData);

            ExamineData baseData = DB.LoadAssetAtPath<ExamineData>("Assets/Content/Data/Examine/String/Structures/Doors/CivilianAirlock.asset");
            ExamineData data = Ensure<ExamineData>(ExaminePath);
            EditorUtility.CopySerialized(baseData, data);
            data.name = Name;
            data.Name = new LocalizedString("Examine", ExamineKey + ".name");
            data.Description = new LocalizedString("Examine", ExamineKey + ".desc");
            EditorUtility.SetDirty(data);
            return data;
        }

        private static void RegisterTile()
        {
            ObjectAssetReference reference = Ensure<ObjectAssetReference>(ReferencePath);
            reference.Id = DB.AssetPathToGUID(PrefabPath);
            reference.Database = ItemsDatabaseGuid;
            EditorUtility.SetDirty(reference);

            SS3D.Data.AssetDatabases.AssetDatabase database = DB.LoadAssetAtPath<SS3D.Data.AssetDatabases.AssetDatabase>(ItemsDatabase);
            AddressableAssetSettingsDefaultObject.Settings.CreateOrMoveEntry(reference.Id, database.AssetGroup).address = PrefabPath;
            database.Assets[reference.Id] = DB.LoadAssetAtPath<GameObject>(PrefabPath);
            EditorUtility.SetDirty(database);

            // Health, layer and type follow the Civilian door; solid, so it blocks sight.
            TileObjectSo baseTile = DB.LoadAssetAtPath<TileObjectSo>(AirlockSkinSetup.TileFolder + "CivilianAirlockVariants/AirlockCivilian.asset");
            TileObjectSo tile = Ensure<TileObjectSo>(TilePath);
            EditorUtility.CopySerialized(baseTile, tile);
            tile.name = "AirlockExternal";
            tile.PrefabAsset = reference;
            tile.blocksVision = true;
            EditorUtility.SetDirty(tile);
        }

        private static T Ensure<T>(string path) where T : ScriptableObject
        {
            T asset = DB.LoadAssetAtPath<T>(path);
            if (asset != null)
                return asset;

            asset = ScriptableObject.CreateInstance<T>();
            DB.CreateAsset(asset, path);
            return asset;
        }
    }
}
#endif
