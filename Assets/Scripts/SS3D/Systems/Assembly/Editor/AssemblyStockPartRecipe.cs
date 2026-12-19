#if UNITY_EDITOR
using System.Collections.Generic;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Assembly.Editor
{
    /// <summary>
    /// Tier-B recipe for upgradeable machine parts (construction.md §9a): refreshes the item of every grade that has a
    /// <see cref="StockPart"/> on its prefab (a new grade starts as a copy of a prefab with its family, grade and name set)
    /// from <c>MachineParts.fbx</c>, the <c>StockPart</c> trait on every stock part and the <c>Powercell</c> trait on every
    /// cell, and the Rapid Part Exchange Device: an item whose storage takes only those two traits.
    /// </summary>
    public static class AssemblyStockPartRecipe
    {
        public const string MachinePartsFolder = "Assets/Content/WorldObjects/Items/Functional/Parts/MachineParts/";
        public const string PowerCellsFolder = "Assets/Content/WorldObjects/Items/Functional/Parts/PowerCells/";
        public const string RpedPrefab = "Assets/Content/WorldObjects/Items/Functional/Tools/Science/RapidPartExchangeDevice.prefab";
        public const string StockPartTraitPath = "Assets/Content/Data/Traits/StockPart.asset";
        public const string PowercellTraitPath = "Assets/Content/Data/Traits/Powercell.asset";
        public const string PartReplacerFilterPath = "Assets/Content/Data/Filters/PartReplacer.asset";

        /// <summary>/tg/'s RPED holds 50 parts.</summary>
        public static readonly Vector2Int RpedStorageSize = new(10, 5);

        /// <summary>Its longest side, metres: a hand tool's, beside the pipe dispenser's 0.45.</summary>
        public const float RpedLength = 0.5f;

        private const string RpedMeshAsset = "Assets/Art/Models/Items/Functional/Tools/Science/RapidPartExchangeDeviceMesh.asset";
        private const string RpedFbx = "Assets/Art/Models/Items/Functional/Tools/Science/RapidPartExchangeDevice.fbx";
        private const string RpedTileFolder = "Assets/Content/Data/TileMap/Resources/Items/Functional/Tools/Science/";
        private const string RpedExamineFolder = "Assets/Content/Data/Examine/String/Items/Functional/Tools/Science/";
        private const string RpedStorageName = "Storage";

        public static int SetupAll()
        {
            int updated = 0;
            StockPartCatalog.ClearCache();
            foreach (StockPartInfo part in StockPartCatalog.All)
            {
                if (AssemblyExamineKeys.IsGeneratedStockPart(part.AssetName))
                {
                    updated += AssemblyItemRecipe.SetupMachinePart(MachinePartsFolder + part.AssetName + ".prefab", part.AssetName,
                        AssemblyExamineKeys.StockPartTitle(part.AssetName), AssemblyExamineKeys.StockPartNameKey(part.AssetName),
                        AssemblyExamineKeys.StockPartDescKey(part.AssetName), part.AssetName);
                }
            }

            Trait stockPart = EnsureTrait(StockPartTraitPath, "StockPart");
            Trait powercell = DB.LoadAssetAtPath<Trait>(PowercellTraitPath);
            foreach (StockPartInfo part in StockPartCatalog.All)
            {
                bool cell = part.Family is StockPartFamily.PowerCell or StockPartFamily.Megacell;
                updated += AddTrait((cell ? PowerCellsFolder : MachinePartsFolder) + part.AssetName + ".prefab", cell ? powercell : stockPart);
            }

            Filter filter = AssemblyPrefabHelper.EnsureAsset<Filter>(PartReplacerFilterPath);
            filter.mustHaveAll = false;
            filter.acceptedTraits = new List<Trait> { stockPart, powercell };
            filter.deniedTraits = new List<Trait>();
            EditorUtility.SetDirty(filter);

            updated += SetupRped(filter);
            DB.SaveAssets();
            return updated;
        }

        private static Trait EnsureTrait(string path, string name)
        {
            Trait trait = AssemblyPrefabHelper.EnsureAsset<Trait>(path);
            trait.name = name;
            EditorUtility.SetDirty(trait);
            return trait;
        }

        private static int AddTrait(string prefabPath, Trait trait)
        {
            if (trait == null)
            {
                Debug.LogError($"[AssemblyStockPartRecipe] Missing trait for {prefabPath}");
                return 0;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            if (root == null)
            {
                Debug.LogError($"[AssemblyStockPartRecipe] Missing {prefabPath}");
                return 0;
            }

            try
            {
                if (!root.TryGetComponent(out Item item))
                {
                    return 0;
                }

                SerializedObject so = new(item);
                SerializedProperty traits = so.FindProperty("_startingTraits");
                for (int i = 0; i < traits.arraySize; i++)
                {
                    if (traits.GetArrayElementAtIndex(i).objectReferenceValue == trait)
                    {
                        return 0;
                    }
                }

                traits.arraySize++;
                traits.GetArrayElementAtIndex(traits.arraySize - 1).objectReferenceValue = trait;
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                return 1;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static int SetupRped(Filter filter)
        {
            const string assetName = AssemblyNames.RapidPartExchangeDevice;
            // A grip set by hand (the Procedural Animation Viewer's carry hold) stays: only a new prefab is given the default one.
            bool created = AssemblyPrefabHelper.EnsureCopiedPrefab(AssemblyItemRecipe.MicroLaserPrefab, RpedPrefab);
            ItemObjectSo itemSo = AssemblyPrefabHelper.RegisterItemSo(RpedPrefab, assetName, RpedTileFolder + assetName + ".asset");
            ExamineData examine = AssemblyPrefabHelper.EnsureExamineData(AssemblyItemRecipe.MicroLaserExamine,
                RpedExamineFolder + assetName + ".asset", AssemblyExamineKeys.RpedNameKey, AssemblyExamineKeys.RpedDescKey);

            GameObject root = PrefabUtility.LoadPrefabContents(RpedPrefab);
            if (root == null)
            {
                return 0;
            }

            try
            {
                root.name = assetName;
                AssemblyItemRecipe.ApplyItemBasics(root, itemSo.PrefabAsset, AssemblyExamineKeys.RpedName, examine,
                    "Functional/Tools/Science/" + assetName, ItemCollisionMaterial.Plastic);

                // The art is about 0.9 m long; held like the pipe dispenser it is cut to a hand tool's length, arms forward.
                Mesh mesh = ImportedItemPrefab.BakeMesh(RpedFbx, "RPEDBody", RpedMeshAsset, false, out _, out Material[] source);
                float scale = RpedLength / Mathf.Max(mesh.bounds.size.x, mesh.bounds.size.y, mesh.bounds.size.z);
                Vector3[] vertices = mesh.vertices;
                for (int i = 0; i < vertices.Length; i++)
                {
                    vertices[i] *= scale;
                }

                mesh.vertices = vertices;
                mesh.RecalculateBounds();
                EditorUtility.SetDirty(mesh);
                AssemblyPrefabHelper.ApplyMeshToPrefab(root, mesh, ImportedItemPrefab.PaletteMaterials(source));
                if (created)
                {
                    AssemblyItemRecipe.CenterAttachmentPoint(root, mesh.bounds.center);
                }

                AttachedContainer storage = EnsureStorage(root.transform, filter);
                ContainerInteractive interactive = AssemblyPrefabHelper.GetOrAdd<ContainerInteractive>(root);
                SerializedObject storageSo = new(storage);
                storageSo.FindProperty("ContainerInteractive").objectReferenceValue = interactive;
                storageSo.ApplyModifiedPropertiesWithoutUndo();
                SerializedObject interactiveSo = new(interactive);
                interactiveSo.FindProperty("attachedContainer").objectReferenceValue = storage;
                interactiveSo.ApplyModifiedPropertiesWithoutUndo();

                PartReplacer replacer = AssemblyPrefabHelper.GetOrAdd<PartReplacer>(root);
                SerializedObject replacerSo = new(replacer);
                replacerSo.FindProperty("_storage").objectReferenceValue = storage;
                replacerSo.ApplyModifiedPropertiesWithoutUndo();

                // Held and aimed as a rifle (the owner, 2026-12-18: it is the bigger tool), pointing from the arms' tips.
                RangedItemExtension.SetUp(root, WeaponHoldStyle.Rifle, new Vector3(0f, mesh.bounds.center.y, mesh.bounds.max.z), Quaternion.identity);

                AssemblyItemRecipe.RebuildNetwork(root);
                PrefabUtility.SaveAsPrefabAsset(root, RpedPrefab);
                return 1;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static AttachedContainer EnsureStorage(Transform parent, Filter filter)
        {
            Transform existing = parent.Find(RpedStorageName);
            GameObject holder = existing != null ? existing.gameObject : new GameObject(RpedStorageName);
            if (existing == null)
            {
                holder.transform.SetParent(parent, false);
            }

            AttachedContainer storage = AssemblyPrefabHelper.GetOrAdd<AttachedContainer>(holder);
            SerializedObject so = new(storage);
            so.FindProperty("_automaticContainerSetUp").boolValue = true;
            so.FindProperty("_hasUi").boolValue = true;
            so.FindProperty("_displayAsSlotInUI").boolValue = false;
            so.FindProperty("_isInteractive").boolValue = true;
            so.FindProperty("_isOpenable").boolValue = false;
            so.FindProperty("_onlyStoreWhenOpen").boolValue = false;
            so.FindProperty("_openWhenContainerViewed").boolValue = false;
            so.FindProperty("_hasCustomInteraction").boolValue = false;
            so.FindProperty("_attachItems").boolValue = true;
            so.FindProperty("_hideItems").boolValue = true;
            so.FindProperty("_saveContents").boolValue = true;
            so.FindProperty("_maxDistance").floatValue = 5f;
            so.FindProperty("_size").vector2IntValue = RpedStorageSize;
            so.FindProperty("_type").intValue = (int)ContainerType.None;
            so.FindProperty("_startFilter").objectReferenceValue = filter;
            so.FindProperty("_maxSizeClass").enumValueIndex = (int)SizeClass.Small;
            so.FindProperty("_maxWeight").floatValue = 50f;
            so.ApplyModifiedPropertiesWithoutUndo();
            return storage;
        }
    }
}
#endif
