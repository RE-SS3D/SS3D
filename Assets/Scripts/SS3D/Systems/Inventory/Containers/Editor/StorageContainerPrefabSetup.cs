#if UNITY_EDITOR
using System.Collections.Generic;
using FishNet.Object;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Adds HasUi storage (<see cref="AttachedContainer"/>) to backpack / toolbelt / locker prefabs
    /// so gear-strip click and <see cref="Interactions.ViewContainerInteraction"/> open StoragePanel.
    /// </summary>
    public static class StorageContainerPrefabSetup
    {
        private readonly struct Target
        {
            public readonly string PrefabPath;
            public readonly Vector2Int Size;
            public readonly SizeClass MaxSizeClass;
            public readonly float MaxWeight;

            /// <summary>Name of the <see cref="Filter"/> asset under <see cref="FilterFolder"/> that limits what the storage takes, or null for any item.</summary>
            public readonly string FilterAsset;

            public Target(string prefabPath, int width, int height, SizeClass maxSizeClass, float maxWeight, string filterAsset = null)
            {
                PrefabPath = prefabPath;
                Size = new Vector2Int(width, height);
                MaxSizeClass = maxSizeClass;
                MaxWeight = maxWeight;
                FilterAsset = filterAsset;
            }
        }

        private const string FilterFolder = "Assets/Content/Data/Filters/";

        private static readonly Target[] Targets =
        {
            // plans/item-size-weight-balance.plan.md: backpack 4x3 takes Normal (it is a Bulky item itself, so
            // bags never nest in bags), toolbelt 6x1 Normal but only for tools (the Toolbelt filter, as /tg/'s belt
            // holds only tools: a Normal crowbar fits, a medkit does not; six slots so the engineer's five tools and a
            // crowbar each have one), the doctor's medical belt 5x1 Small and only for Medical items (as /tg/'s medical
            // belt is apart from its utility belt), lockers take anything including full gas tanks.
            new("Assets/Content/WorldObjects/Items/Clothing/Backpack.prefab", 4, 3, SizeClass.Normal, 25f),
            new("Assets/Content/WorldObjects/Items/Clothing/BackpackCommand.prefab", 4, 3, SizeClass.Normal, 25f),
            new("Assets/Content/WorldObjects/Items/Clothing/BackpackMedical.prefab", 4, 3, SizeClass.Normal, 25f),
            new("Assets/Content/WorldObjects/Items/Clothing/BackpackSecurity.prefab", 4, 3, SizeClass.Normal, 25f),
            new("Assets/Content/WorldObjects/Items/Clothing/Toolbelt.prefab", 6, 1, SizeClass.Normal, 6f, "Toolbelt"),
            new("Assets/Content/WorldObjects/Items/Clothing/MedicalBelt.prefab", 5, 1, SizeClass.Small, 6f, "MedicalBelt"),
            new("Assets/Content/WorldObjects/Furniture/Storage/Lockers/Locker.prefab", 4, 4, SizeClass.Huge, 80f),
            new("Assets/Content/WorldObjects/Furniture/Storage/Lockers/LockerSecure.prefab", 4, 4, SizeClass.Huge, 80f),
            new("Assets/Content/WorldObjects/Furniture/Storage/Lockers/SecurityLocker.prefab", 4, 4, SizeClass.Huge, 80f),
        };

        /// <summary>BatchMode: <c>-executeMethod SS3D.Systems.Inventory.Containers.Editor.StorageContainerPrefabSetup.HookUpBatch</c>
        /// Prefer <see cref="InventoryContentPrefabRecipes.RunAllBatch"/> for domain re-runs.</summary>
        public static void HookUpBatch()
        {
            int updated = HookUpAll();
            Debug.Log($"[StorageContainerPrefabSetup] Hooked up {updated} / {Targets.Length} prefabs.");
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(updated > 0 ? 0 : 1);
            }
        }

        public static int HookUpAll()
        {
            int updated = 0;
            foreach (Target target in Targets)
            {
                if (HookUpPrefab(target))
                {
                    updated++;
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return updated;
        }

        private static bool HookUpPrefab(Target target)
        {
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(target.PrefabPath);
            if (prefabRoot == null)
            {
                Debug.LogError($"[StorageContainerPrefabSetup] Missing prefab: {target.PrefabPath}");
                return false;
            }

            try
            {
                if (!prefabRoot.TryGetComponent(out NetworkObject networkObject))
                {
                    Debug.LogError($"[StorageContainerPrefabSetup] No NetworkObject on {target.PrefabPath}");
                    return false;
                }

                if (TryFindExistingStorage(prefabRoot, out AttachedContainer existing))
                {
                    ApplyStorageSettings(existing, target);
                    EnsureContainerInteractive(prefabRoot, existing);
                    PrefabUtility.SaveAsPrefabAsset(prefabRoot, target.PrefabPath);
                    Debug.Log($"[StorageContainerPrefabSetup] Updated existing storage on {target.PrefabPath}");
                    return true;
                }

                GameObject storageGo = new("Storage");
                storageGo.transform.SetParent(prefabRoot.transform, false);
                AttachedContainer storage = storageGo.AddComponent<AttachedContainer>();
                ApplyStorageSettings(storage, target);
                EnsureContainerInteractive(prefabRoot, storage);
                PrefabUtility.SaveAsPrefabAsset(prefabRoot, target.PrefabPath);
                Debug.Log($"[StorageContainerPrefabSetup] Added Storage child on {target.PrefabPath} ({target.Size.x}x{target.Size.y}, max {target.MaxSizeClass})");
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        private static bool TryFindExistingStorage(GameObject root, out AttachedContainer storage)
        {
            storage = null;
            foreach (AttachedContainer candidate in root.GetComponentsInChildren<AttachedContainer>(true))
            {
                if (candidate.DisplayAsSlotInUI)
                {
                    continue;
                }

                // Prefer HasUi grids; otherwise take the first non-slot container under this prefab.
                if (candidate.HasUi || storage == null)
                {
                    storage = candidate;
                    if (candidate.HasUi)
                    {
                        return true;
                    }
                }
            }

            return storage != null;
        }

        private static void ApplyStorageSettings(AttachedContainer storage, Target target)
        {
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
            so.FindProperty("_maxDistance").floatValue = 5f;
            so.FindProperty("_size").vector2IntValue = target.Size;
            so.FindProperty("_type").intValue = (int)ContainerType.None;
            so.FindProperty("_startFilter").objectReferenceValue = target.FilterAsset == null
                ? null
                : AssetDatabase.LoadAssetAtPath<Filter>(FilterFolder + target.FilterAsset + ".asset");
            so.FindProperty("_maxSizeClass").enumValueIndex = (int)target.MaxSizeClass;
            so.FindProperty("_maxWeight").floatValue = target.MaxWeight;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(storage);
        }

        private static void EnsureContainerInteractive(GameObject root, AttachedContainer storage)
        {
            ContainerInteractive interactive = root.GetComponent<ContainerInteractive>();
            if (interactive == null)
            {
                interactive = root.AddComponent<ContainerInteractive>();
            }

            SerializedObject storageSo = new(storage);
            storageSo.FindProperty("ContainerInteractive").objectReferenceValue = interactive;
            storageSo.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject interactiveSo = new(interactive);
            interactiveSo.FindProperty("attachedContainer").objectReferenceValue = storage;
            interactiveSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(interactive);
            EditorUtility.SetDirty(storage);
        }

    }
}
#endif
