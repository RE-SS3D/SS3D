using System.IO;
using FishNet.Object;
using SS3D.Editor.PrefabKit;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Shuttles.Editor
{
    /// <summary>
    /// Builds the prototype's moving grid (Documents/plans/shuttle-grids.plan.md, Phase 1): a flat deck with walls on three
    /// sides, open at the front (+Z), the way it flies. Only mppm:shuttle-grid spawns it. Safe to rerun.
    /// </summary>
    public static class ShuttlePlatformRecipe
    {
        public const string PrefabPath = "Assets/Content/WorldObjects/World/Shuttles/ShuttlePlatform.prefab";

        /// <summary>The deck's side, wall height and slab thickness (metres).</summary>
        private const float Side = 14f;
        private const float WallHeight = 2f;
        private const float Thickness = 0.2f;

        [MenuItem("SS3D/Shuttles/Build Prototype Platform")]
        public static void Build()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            GameObject root = new(Path.GetFileNameWithoutExtension(PrefabPath));
            try
            {
                root.AddComponent<NetworkObject>();
                SerializedObject grid = new(root.AddComponent<ShuttleGrid>());
                grid.FindProperty("_deck").rectValue = new Rect(-Side / 2f, -Side / 2f, Side, Side);
                grid.ApplyModifiedPropertiesWithoutUndo();
                root.AddComponent<GridCargo>();

                const float edge = (Side - Thickness) / 2f;
                const float middle = WallHeight / 2f;
                AddBox(root, "Deck", new Vector3(0f, -Thickness / 2f, 0f), new Vector3(Side, Thickness, Side));
                AddBox(root, "WallLeft", new Vector3(-edge, middle, 0f), new Vector3(Thickness, WallHeight, Side));
                AddBox(root, "WallRight", new Vector3(edge, middle, 0f), new Vector3(Thickness, WallHeight, Side));
                AddBox(root, "WallBack", new Vector3(0f, middle, -edge), new Vector3(Side, WallHeight, Thickness));
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                if (!NetworkPrefabRegistration.Register(prefab.GetComponent<NetworkObject>()))
                {
                    Debug.LogError($"[ShuttlePlatformRecipe] No {NetworkPrefabRegistration.DefaultPrefabObjectsPath}");
                }
            }
            finally
            {
                Object.DestroyImmediate(root);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[ShuttlePlatformRecipe] Built {PrefabPath}");
        }

        private static void AddBox(GameObject root, string name, Vector3 at, Vector3 size)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(root.transform, false);
            box.transform.localPosition = at;
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/Content/WorldObjects/Structures/Floors/Tiles/Light/LightFloorPanel.mat");
        }
    }
}
