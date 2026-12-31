#if UNITY_EDITOR
using FishNet.Object;
using FishNet.Observing;
using SS3D.Data.AssetDatabases;
using SS3D.Editor.PrefabKit;
using SS3D.Systems.Assembly;
using SS3D.Systems.Assembly.Editor;
using SS3D.Systems.Cargo.Bounties;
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
    /// Tier-B recipe for the civilian bounty pad (cargo.md §7a) and its circuit board: the export pad's shape in grey, with
    /// blue lights around the plate while it charges. It has a panel and parts, as /tg/'s. A stand-in until it has a model of its
    /// own. Idempotent.
    /// </summary>
    public static class BountyPadSetup
    {
        public const string PrefabPath = "Assets/Content/WorldObjects/Furniture/Machines/Supply/BountyPad.prefab";
        public const string TileAssetPath = "Assets/Content/Data/TileMap/Resources/Furniture/Machines/Supply/BountyPad.asset";

        private const string Name = AssemblyNames.BountyPad;
        private const string ExaminePath = "Assets/Content/Data/Examine/String/Furniture/Machines/Supply/BountyPad.asset";
        private const string Boards = "Assets/Content/WorldObjects/Items/Functional/Parts/CircuitBoards/";

        // Between the border and the plate, so it shows as a ring.
        private const float LightsSize = 0.88f;
        private const float LightsHeight = 0.001f;

        private static readonly Vector3 OverSize = new(0.8f, 1.5f, 0.8f);
        private static readonly Color Lights = new(0.2f, 0.65f, 1f);

        public static void SetupAll()
        {
            ObjectAssetReference reference = CargoRecipeKit.RegisterPrefab(CargoPadSetup.Template, PrefabPath, Name);
            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                root.name = Name;
                CargoRecipeKit.StripTo(root, nameof(NetworkObject), nameof(NetworkObserver), nameof(PlacedTileObject));
                CargoPadSetup.Slabs(root.transform, Name, new Color(0.42f, 0.45f, 0.5f));
                GameObject lights = CargoPadSetup.Slab(root.transform, "Lights", LightsSize, LightsHeight,
                    CargoRecipeKit.FlatMaterial(CargoPadSetup.MaterialFolder + Name + "Lights.mat", Lights, Lights * 3f));
                lights.SetActive(false);

                GameObject over = new("Over") { layer = LayerMask.NameToLayer("Ignore Raycast") };
                over.transform.SetParent(root.transform, false);
                BoxCollider box = over.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = OverSize;
                box.center = new Vector3(0f, OverSize.y / 2f, 0f);

                SerializedObject pad = new(root.TryGetComponent(out BountyPad existing) ? existing : root.AddComponent<BountyPad>());
                pad.FindProperty("_over").objectReferenceValue = box;
                pad.FindProperty("_lights").objectReferenceValue = lights;
                pad.ApplyModifiedPropertiesWithoutUndo();
                root.AddComponent<StructuralIntegrityPresenter>();
                root.AddComponent<Selectable>();
                AssemblyMachineTeardownRecipe.SetupMachine(root, Name);
                ImportedItemPrefab.WireExamine(root, "furniture.machines.bounty_pad", ExaminePath, "Civilian bounty pad",
                    "A machine designed to send civilian bounty targets to CentCom.");
                NetworkPrefabBehaviours.Rebuild(root.GetComponent<NetworkObject>());
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            TileObjectSo tile = CargoRecipeKit.EnsureTileObject(TileAssetPath, reference, TileLayer.FurnitureBase, 0f);
            tile.structuralDamageEnabled = true;
            tile.hasMechanism = true;
            EditorUtility.SetDirty(tile);

            (string title, string nameKey, string descKey, string[] meshes) = AssemblyItemRecipe.BoardItems[AssemblyNames.BountyPadBoard];
            AssemblyItemRecipe.SetupBoard(Boards + AssemblyNames.BountyPadBoard + ".prefab", AssemblyNames.BountyPadBoard, title, nameKey,
                descKey, meshes);
            DB.SaveAssets();
        }
    }
}
#endif
