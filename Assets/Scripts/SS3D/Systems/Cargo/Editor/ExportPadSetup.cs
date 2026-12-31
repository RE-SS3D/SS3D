#if UNITY_EDITOR
using FishNet.Object;
using FishNet.Observing;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Selection;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Cargo.Editor
{
    /// <summary>
    /// Tier-B recipe for the export pad (cargo.md §7): the cargo pad's two slabs with a blue border, and a trigger over it that
    /// knows what stands there. Nothing blocks or picks it up, so crates are dragged across it. Idempotent.
    /// </summary>
    public static class ExportPadSetup
    {
        public const string Name = "ExportPad";
        public const string PrefabPath = "Assets/Content/WorldObjects/Furniture/Machines/Supply/ExportPad.prefab";
        public const string TileAssetPath = "Assets/Content/Data/TileMap/Resources/Furniture/Machines/Supply/ExportPad.asset";

        private const string ExaminePath = "Assets/Content/Data/Examine/String/Furniture/Machines/Supply/ExportPad.asset";
        private const string OverChild = "Over";

        // Inside the tile, so what stands next to the pad isn't sold, and a person's height.
        private static readonly Vector3 OverSize = new(0.8f, 1.5f, 0.8f);

        public static ObjectAssetReference SetupAll()
        {
            ObjectAssetReference reference = CargoRecipeKit.RegisterPrefab(CargoPadSetup.Template, PrefabPath, Name);
            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                root.name = Name;
                CargoRecipeKit.StripTo(root, nameof(NetworkObject), nameof(NetworkObserver), nameof(PlacedTileObject));
                CargoPadSetup.Slabs(root.transform, Name, new Color(0.08f, 0.38f, 0.62f));

                GameObject over = new(OverChild) { layer = LayerMask.NameToLayer("Ignore Raycast") };
                over.transform.SetParent(root.transform, false);
                BoxCollider box = over.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = OverSize;
                box.center = new Vector3(0f, OverSize.y / 2f, 0f);

                SerializedObject pad = new(root.TryGetComponent(out ExportPad existing) ? existing : root.AddComponent<ExportPad>());
                pad.FindProperty("_over").objectReferenceValue = box;
                pad.ApplyModifiedPropertiesWithoutUndo();
                root.AddComponent<StructuralIntegrityPresenter>();
                root.AddComponent<Selectable>();
                ImportedItemPrefab.WireExamine(root, "furniture.machines.export_pad", ExaminePath, "Export pad",
                    "Goods left here are sold off-station from the supply ordering console.");
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            TileObjectSo tile = CargoRecipeKit.EnsureTileObject(TileAssetPath, reference, TileLayer.FurnitureBase, 0f);
            tile.structuralDamageEnabled = true;
            tile.hasMechanism = true;
            DB.SaveAssets();
            return reference;
        }
    }
}
#endif
