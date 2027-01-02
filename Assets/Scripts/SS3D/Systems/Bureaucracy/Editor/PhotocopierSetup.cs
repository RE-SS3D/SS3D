#if UNITY_EDITOR
using System;
using System.Linq;
using FishNet.Component.Transforming;
using FishNet.Object;
using FishNet.Observing;
using SS3D.Data.AssetDatabases;
using SS3D.Editor.PrefabKit;
using SS3D.Systems.Assembly;
using SS3D.Systems.Assembly.Editor;
using SS3D.Systems.Cargo.Editor;
using SS3D.Systems.Electricity;
using SS3D.Systems.Examine.Editor;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Engineering;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Bureaucracy.Editor
{
    /// <summary>
    /// Tier-B recipe for the photocopier (paper.md §9), its toner cartridge and its circuit board. A copy of the ChemMaster
    /// stripped to its machine base (tile object, power, maintenance panel, teardown), with <c>Photocopier.fbx</c> from
    /// <c>Tools/export_item_meshes.py</c>. The cartridge borrows the megacell's model, smaller, having none yet. Idempotent.
    /// </summary>
    public static class PhotocopierSetup
    {
        public const string PrefabPath = "Assets/Content/WorldObjects/Furniture/Machines/Generic/Photocopier.prefab";
        public const string TileAssetPath = "Assets/Content/Data/TileMap/Resources/Furniture/Machines/General/Photocopier.asset";
        public const string TonerName = "TonerCartridge";

        private const string Name = AssemblyNames.Photocopier;
        private const string Template = "Assets/Content/WorldObjects/Furniture/Machines/Medical/ChemMaster.prefab";
        private const string Art = "Assets/Art/Models/Furniture/Machines/Generic/";
        private const string ExaminePath = "Assets/Content/Data/Examine/String/Furniture/Machines/General/Photocopier.asset";
        private const string Boards = "Assets/Content/WorldObjects/Items/Functional/Parts/CircuitBoards/";
        private const string PrintSound = "Assets/Art/Sound/Furniture/Machines/TG/Printer.ogg";
        private const string WindowType = "SS3D.UI.MachineInterface.PhotocopierInterfaceController, SS3D.UI.MachineInterface";
        private const string TonerModel = "Assets/Art/Models/Items/Functional/Parts/MegaCells.fbx";

        // Out of the paper chute on its side.
        private static readonly Vector3 OutputAt = new(-0.6f, 0.45f, 0f);

        private static readonly string[] KeptComponents =
        {
            nameof(NetworkObject), nameof(NetworkObserver), "Selectable", nameof(PlacedTileObject), nameof(StructuralIntegrityPresenter),
            "StructuralIntegrityExaminable", nameof(MaintenancePanel), nameof(MachineTeardown), "ElectricDeviceAdjacencyConnector",
            nameof(MachinePowerConsumer), nameof(FloorBolts), nameof(Rigidbody), nameof(NetworkTransform), "Draggable",
        };

        public static void SetupAll()
        {
            ImportedItemPrefab.RegisterSound(PrintSound);
            CargoRecipeKit.WriteItemConstants(new (string, string)[] { (TonerName, SetupToner().Id) });
            SetupMachine();
            (string title, string nameKey, string descKey, string[] meshes) = AssemblyItemRecipe.BoardItems[AssemblyNames.PhotocopierBoard];
            AssemblyItemRecipe.SetupBoard(Boards + AssemblyNames.PhotocopierBoard + ".prefab", AssemblyNames.PhotocopierBoard, title, nameKey,
                descKey, meshes);
            DB.SaveAssets();
        }

        private static ObjectAssetReference SetupToner()
        {
            Mesh mesh = DisposalParcelPrefabSetup.Fitted(TonerModel, TonerName, 0.24f, out Material[] materials, "MegaCell");
            return DisposalParcelPrefabSetup.Build(TonerName, "Toner Cartridge", "items.tools.toner_cartridge",
                "A small, lightweight cartridge of Nanotrasen ValueBrand toner. Fits photocopiers and autopainters alike.", mesh,
                materials, keepContainer: false,
                (root, reference) => HandLabelerSetup.Ensure(root, typeof(TonerCartridge)));
        }

        private static void SetupMachine()
        {
            DB.ImportAsset(Art + "Photocopier.fbx", ImportAssetOptions.ForceSynchronousImport);
            Mesh mesh = ImportedItemPrefab.BakeMesh(Art + "Photocopier.fbx", Name, Art + "PhotocopierMesh.asset", true, out _, out Material[] source);
            ObjectAssetReference reference = CargoRecipeKit.RegisterPrefab(Template, PrefabPath, Name);
            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                root.name = Name;
                CargoRecipeKit.StripTo(root, KeptComponents);

                Transform model = ImportedItemPrefab.EnsureChild(root, "Model");
                model.gameObject.layer = root.layer;
                model.localPosition = new Vector3(0f, mesh.bounds.extents.y, 0f);
                ImportedItemPrefab.SetMesh(model.gameObject, mesh, ImportedItemPrefab.PaletteMaterials(source));
                model.gameObject.AddComponent<BoxCollider>().size = mesh.bounds.size;

                Transform output = ImportedItemPrefab.EnsureChild(root, "Output");
                output.localPosition = OutputAt;

                SerializedObject copier = new(root.AddComponent<Photocopier>());
                copier.FindProperty("_tray").objectReferenceValue = Slot(root, "Tray");
                copier.FindProperty("_tonerSlot").objectReferenceValue = Slot(root, "TonerSlot");
                copier.FindProperty("_output").objectReferenceValue = output;
                copier.ApplyModifiedPropertiesWithoutUndo();
                HandLabelerSetup.Ensure(root, Type.GetType(WindowType) ?? throw new InvalidOperationException("Missing " + WindowType));

                AssemblyMachineTeardownRecipe.SetupMachine(root, Name);
                FloorBoltsPrefabSetup.Bolt(root);
                ImportedItemPrefab.WireExamine(root, "furniture.machines.photocopier", ExaminePath, "Photocopier",
                    "Used to copy important documents and anatomy studies.");
                NetworkPrefabBehaviours.Rebuild(root.GetComponent<NetworkObject>());
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            TileObjectSo tile = CargoRecipeKit.EnsureTileObject(TileAssetPath, reference, TileLayer.FurnitureBase, 0f);
            TileObjectSo template = DB.LoadAssetAtPath<TileObjectSo>("Assets/Content/Data/TileMap/Resources/Furniture/Machines/Medical/ChemMaster.asset");
            tile.layer = template.layer;
            tile.structuralDamageEnabled = true;
            tile.hasMechanism = true;
            EditorUtility.SetDirty(tile);
        }

        /// <summary>A hidden place for one thing, worked from the machine and its window only.</summary>
        private static AttachedContainer Slot(GameObject root, string name)
        {
            Transform child = ImportedItemPrefab.EnsureChild(root, name);
            child.localPosition = new Vector3(0f, 0.6f, 0f);
            AttachedContainer slot = child.gameObject.AddComponent<AttachedContainer>();
            SerializedObject so = new(slot);
            so.FindProperty("_size").vector2IntValue = Vector2Int.one;
            so.FindProperty("_attachItems").boolValue = true;
            so.FindProperty("_hideItems").boolValue = true;
            so.FindProperty("_isInteractive").boolValue = false;
            so.FindProperty("_hasUi").boolValue = false;
            so.FindProperty("_isOpenable").boolValue = false;
            so.FindProperty("_saveContents").boolValue = true;
            so.FindProperty("_type").intValue = (int)ContainerType.None;
            so.FindProperty("_maxSizeClass").enumValueIndex = (int)SizeClass.Small;
            so.FindProperty("_maxWeight").floatValue = 5f;
            so.ApplyModifiedPropertiesWithoutUndo();
            return slot;
        }
    }
}
#endif
