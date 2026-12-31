#if UNITY_EDITOR
using FishNet.Object;
using FishNet.Observing;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Cargo.Editor
{
    /// <summary>
    /// Tier-B recipe for the cargo pad (cargo.md §2), run by <see cref="CargoContentPrefabRecipes"/>. The game has no
    /// floor plate or decal model, so the pad is two thin boxes: a dark plate with a yellow border showing around it.
    /// It has no collider, so nothing blocks it or picks it up. It starts as a copy of a vending machine (networked
    /// tile object with <see cref="PlacedTileObject"/>) stripped to that base, gains a <see cref="CargoPad"/>, and is
    /// registered as a furniture-layer tile object so the map editor and station JSON can place it. Idempotent.
    /// </summary>
    public static class CargoPadSetup
    {
        public const string Name = "CargoPad";
        public const string PrefabPath = "Assets/Content/WorldObjects/Furniture/Machines/Supply/CargoPad.prefab";
        public const string TileAssetPath = "Assets/Content/Data/TileMap/Resources/Furniture/Machines/Supply/CargoPad.asset";

        internal const string Template = "Assets/Content/WorldObjects/Furniture/Machines/Vendors/VendorHotDrinks.prefab";
        internal const string MaterialFolder = "Assets/Art/Models/Furniture/Machines/Supply/";

        // All but flat: a paper lies 1.5 mm off the floor, and has to show on a pad.
        private const float BorderSize = 0.96f;
        private const float BorderHeight = 0.0008f;
        private const float PlateSize = 0.82f;
        private const float PlateHeight = 0.0012f;

        public static ObjectAssetReference SetupAll()
        {
            ObjectAssetReference reference = CargoRecipeKit.RegisterPrefab(Template, PrefabPath, Name);
            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                root.name = Name;
                CargoRecipeKit.StripTo(root, nameof(NetworkObject), nameof(NetworkObserver), nameof(PlacedTileObject));
                Slabs(root.transform, Name, new Color(0.82f, 0.6f, 0.08f));
                if (!root.TryGetComponent(out CargoPad _))
                {
                    root.AddComponent<CargoPad>();
                }

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            CargoRecipeKit.EnsureTileObject(TileAssetPath, reference, TileLayer.FurnitureBase, 0f);
            DB.SaveAssets();
            return reference;
        }

        /// <summary>A pad's look: a dark plate in a border of <paramref name="color"/>, whose material is <paramref name="pad"/>'s own.</summary>
        internal static void Slabs(Transform root, string pad, Color color)
        {
            Slab(root, "Border", BorderSize, BorderHeight, CargoRecipeKit.FlatMaterial(MaterialFolder + pad + "Border.mat", color, null));
            Slab(root, "Plate", PlateSize, PlateHeight,
                CargoRecipeKit.FlatMaterial(MaterialFolder + "CargoPadPlate.mat", new Color(0.13f, 0.14f, 0.16f), null));
        }

        /// <summary>A flat box lying on the floor: <paramref name="size"/> square, <paramref name="height"/> tall.</summary>
        internal static GameObject Slab(Transform parent, string name, float size, float height, Material material)
        {
            GameObject slab = new(name);
            slab.transform.SetParent(parent, false);
            slab.transform.localPosition = new Vector3(0f, height / 2f, 0f);
            slab.transform.localScale = new Vector3(size, height, size);
            slab.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            MeshRenderer renderer = slab.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return slab;
        }
    }
}
#endif
