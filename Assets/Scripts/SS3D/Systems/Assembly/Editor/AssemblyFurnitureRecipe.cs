#if UNITY_EDITOR
using System.Collections.Generic;
using SS3D.Systems.Selection;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Assembly.Editor
{
    /// <summary>
    /// Tier-B recipe: attaches <see cref="FurnitureAssembly"/> to every table prefab and every furniture
    /// variant declared in <see cref="AssemblyFurnitureFamilies.Families"/> so adding a new cosmetic variant
    /// requires no manual prefab wiring.
    /// </summary>
    public static class AssemblyFurnitureRecipe
    {
        public static readonly (string Path, bool CheckSurfaceClutter)[] TableTargets =
        {
            ("Assets/Content/WorldObjects/Furniture/Generic/Surfaces/Tables/TableFrameSteel.prefab", true),
            ("Assets/Content/WorldObjects/Furniture/Generic/Surfaces/Tables/TableSteel.prefab", true),
            ("Assets/Content/WorldObjects/Furniture/Generic/Surfaces/Tables/TableGlass.prefab", true),
            ("Assets/Content/WorldObjects/Furniture/Generic/Surfaces/Tables/TableFrameWood.prefab", true),
            ("Assets/Content/WorldObjects/Furniture/Generic/Surfaces/Tables/TableWood.prefab", true),
            ("Assets/Content/WorldObjects/Furniture/Generic/Surfaces/Tables/TablePoker.prefab", true),
        };

        /// <summary>All table and declarative furniture-variant prefabs wired by this recipe.</summary>
        public static IEnumerable<(string Path, bool CheckSurfaceClutter)> AllTargets()
        {
            foreach ((string path, bool clutter) in TableTargets)
            {
                yield return (path, clutter);
            }

            foreach (FurnitureFamilySpec family in AssemblyFurnitureFamilies.Families)
            {
                foreach (FurnitureVariantSpec variant in family.Variants)
                {
                    if (!string.IsNullOrEmpty(variant.PrefabPath))
                    {
                        yield return (variant.PrefabPath, false);
                    }
                }
            }
        }

        public static int SetupAll()
        {
            int updated = 0;
            HashSet<string> visited = new(System.StringComparer.Ordinal);
            foreach ((string path, bool checkSurfaceClutter) in AllTargets())
            {
                if (!visited.Add(path))
                {
                    continue;
                }

                GameObject root = PrefabUtility.LoadPrefabContents(path);
                if (root == null)
                {
                    Debug.LogError($"[AssemblyFurnitureRecipe] Missing prefab: {path}");
                    continue;
                }

                try
                {
                    if (root.GetComponent<Selectable>() == null && root.GetComponentInParent<Selectable>() == null)
                    {
                        AssemblyPrefabHelper.GetOrAdd<Selectable>(root);
                    }

                    FurnitureAssembly host = AssemblyPrefabHelper.GetOrAdd<FurnitureAssembly>(root);
                    SerializedObject so = new(host);
                    so.FindProperty("_nodeOverride").stringValue = string.Empty;
                    so.FindProperty("_checkSurfaceClutter").boolValue = checkSurfaceClutter;
                    so.ApplyModifiedPropertiesWithoutUndo();

                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    updated++;
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            AssetDatabase.SaveAssets();
            return updated;
        }
    }
}
#endif
