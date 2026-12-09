#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Tier-B recipe (registered on <see cref="InventoryContentPrefabRecipes"/>): every wearable garment (a prefab with
    /// <see cref="Cloth"/>) carries <see cref="ClothSoot"/>, so fire soot stays with the item. Base prefabs go first and a
    /// variant that inherits the component is left alone. Idempotent.
    /// </summary>
    public static class ClothSootPrefabSetup
    {
        private const string ContentRoot = "Assets/Content";

        /// <summary>Number of prefabs changed.</summary>
        public static int SetupAll()
        {
            var paths = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { ContentRoot }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab != null && prefab.TryGetComponent(out Cloth _))
                    paths.Add(path);
            }

            int updated = 0;
            // Bases before variants: once a base has it, its variants inherit it.
            foreach (string path in paths.OrderBy(VariantDepth))
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab.TryGetComponent(out ClothSoot _))
                    continue;

                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    root.AddComponent<ClothSoot>();
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    updated++;
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            if (updated > 0)
                Debug.Log($"[ClothSootPrefabSetup] ClothSoot added to {updated} garment prefab(s)");
            return updated;
        }

        private static int VariantDepth(string path)
        {
            int depth = 0;
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            while (prefab != null && PrefabUtility.GetPrefabAssetType(prefab) == PrefabAssetType.Variant && depth < 16)
            {
                prefab = PrefabUtility.GetCorrespondingObjectFromSource(prefab);
                depth++;
            }

            return depth;
        }
    }
}
#endif
