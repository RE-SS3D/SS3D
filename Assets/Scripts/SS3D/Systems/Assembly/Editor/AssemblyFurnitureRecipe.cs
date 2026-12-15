#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Assembly.Editor
{
    /// <summary>
    /// Tier-B recipe: attaches <see cref="FurnitureAssembly"/> to buildable/deconstructible freestanding
    /// furniture prefabs (tables, table frames, office chairs, ordinary locker, dinner booth).
    /// Office chair color variants inherit <see cref="FurnitureAssembly"/> from <c>OfficeChair.prefab</c>
    /// and resolve their node from their own <c>PlacedTileObject.NameString</c>.
    /// </summary>
    public static class AssemblyFurnitureRecipe
    {
        public static readonly (string Path, bool CheckSurfaceClutter)[] Targets =
        {
            ("Assets/Content/WorldObjects/Furniture/Generic/Surfaces/Tables/TableFrameSteel.prefab", true),
            ("Assets/Content/WorldObjects/Furniture/Generic/Surfaces/Tables/TableSteel.prefab", true),
            ("Assets/Content/WorldObjects/Furniture/Generic/Surfaces/Tables/TableGlass.prefab", true),
            ("Assets/Content/WorldObjects/Furniture/Generic/Surfaces/Tables/TableFrameWood.prefab", true),
            ("Assets/Content/WorldObjects/Furniture/Generic/Surfaces/Tables/TableWood.prefab", true),
            ("Assets/Content/WorldObjects/Furniture/Generic/Seats/Chairs/Office/OfficeChair.prefab", false),
            ("Assets/Content/WorldObjects/Furniture/Storage/Lockers/Locker.prefab", false),
            ("Assets/Content/WorldObjects/Furniture/Generic/Seats/DinnerBooth.prefab", false),
        };

        public static int SetupAll()
        {
            int updated = 0;
            foreach ((string path, bool checkSurfaceClutter) in Targets)
            {
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                if (root == null)
                {
                    Debug.LogError($"[AssemblyFurnitureRecipe] Missing prefab: {path}");
                    continue;
                }

                try
                {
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
