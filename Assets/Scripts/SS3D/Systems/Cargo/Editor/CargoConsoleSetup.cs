#if UNITY_EDITOR
using System;
using FishNet.Object;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Electricity;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Cargo.Editor
{
    /// <summary>
    /// Tier-B recipe for the cargo ordering console (cargo.md §2), run by <see cref="CargoContentPrefabRecipes"/> after the
    /// catalog and the crate. The model is Eiko's retro Cargo Computer (<c>ClassicComputers.fbx</c> from
    /// <c>Tools/export_classic_computers.py</c>), whose Monitor slot plays the supply screen video
    /// (<c>Art/Videos/Consoles/ConsoleSupply.webm</c>) through <see cref="MachineScreenVideo"/>. The prefab is a copy of a
    /// vending machine stripped to its machine base (networked tile object, selectable, power connection and light
    /// dimming), with a box collider so interaction needs reach, a <see cref="BasicPowerConsumer"/> (the controller reads
    /// that one) and a <see cref="CargoConsoleController"/> pointing at the catalog and the crate. Registered as a furniture-layer
    /// tile object so the map editor and station JSON can place it. Idempotent.
    /// </summary>
    public static class CargoConsoleSetup
    {
        public const string Name = "CargoOrderingConsole";
        public const string PrefabPath = "Assets/Content/WorldObjects/Furniture/Machines/Supply/CargoOrderingConsole.prefab";
        public const string TileAssetPath = "Assets/Content/Data/TileMap/Resources/Furniture/Machines/Supply/CargoOrderingConsole.asset";

        private const string Template = "Assets/Content/WorldObjects/Furniture/Machines/Vendors/VendorHotDrinks.prefab";
        private const string Art = "Assets/Art/Models/Furniture/Machines/Computers/";
        private const string Model = Art + "ClassicComputers.fbx";
        private const string MeshName = "ClassicComputerCargo";
        private const string ScreenSlot = "Monitor";
        private const string ScreenVideo = "Assets/Art/Videos/Consoles/ConsoleSupply.webm";
        private const string ScreenLitPath = Art + "ConsoleScreenLit.mat";
        private const string ScreenOffPath = Art + "ConsoleScreenOff.mat";
        private const string ExaminePath = "Assets/Content/Data/Examine/String/Furniture/Machines/Supply/CargoOrderingConsole.asset";

        // What the vending machine template keeps: the machine base. Everything else (its controller, ambient loop,
        // structural-integrity presentation, mesh collider, power consumer and child meshes) is dropped.
        private static readonly string[] KeptComponents =
        {
            nameof(MeshFilter), nameof(MeshRenderer), "NetworkObject", "NetworkObserver", "Selectable",
            "ElectricDeviceAdjacencyConnector", nameof(ConsumerPowerVisual), nameof(PlacedTileObject),
        };

        public static ObjectAssetReference SetupAll(ObjectAssetReference crate, ObjectAssetReference largeCrate)
        {
            SupplyCatalog catalog = DB.LoadAssetAtPath<SupplyCatalog>(SupplyCatalogSetup.CatalogPath);
            if (catalog == null)
            {
                throw new InvalidOperationException("Missing supply catalog " + SupplyCatalogSetup.CatalogPath + " (SupplyCatalogSetup)");
            }

            if (crate == null || largeCrate == null)
            {
                throw new InvalidOperationException("Build the supply crate first (SupplyCrateSetup)");
            }

            DB.ImportAsset(Model, ImportAssetOptions.ForceSynchronousImport);
            Mesh mesh = ImportedItemPrefab.BakeMesh(Model, MeshName, Art + "CargoConsoleMesh.asset", false, out _,
                out Material[] sourceMaterials);
            Material screenOff = CargoRecipeKit.FlatMaterial(ScreenOffPath, new Color(0.03f, 0.04f, 0.035f), null);
            Material screenLit = ScreenLitTemplate();
            DB.ImportAsset(ScreenVideo, ImportAssetOptions.ForceSynchronousImport);
            UnityEngine.Video.VideoClip clip = DB.LoadAssetAtPath<UnityEngine.Video.VideoClip>(ScreenVideo);
            if (clip == null)
            {
                throw new InvalidOperationException("Missing screen video " + ScreenVideo);
            }

            Material[] materials = CargoRecipeKit.GameMaterials(sourceMaterials, screenOff);
            int screenIndex = Array.FindIndex(sourceMaterials, m => m != null && m.name.StartsWith(ScreenSlot, StringComparison.Ordinal));
            if (screenIndex < 0)
            {
                throw new InvalidOperationException($"{MeshName} has no {ScreenSlot} material slot for its screen");
            }

            materials[screenIndex] = screenOff;

            ObjectAssetReference reference = CargoRecipeKit.RegisterPrefab(Template, PrefabPath, Name);
            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                root.name = Name;
                CargoRecipeKit.StripTo(root, KeptComponents);

                root.GetComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer renderer = root.GetComponent<MeshRenderer>();
                renderer.sharedMaterials = materials;

                // Without a collider the interaction point never resolves and the range check passes from anywhere
                // (machine-interface map, Pitfalls).
                BoxCollider box = root.AddComponent<BoxCollider>();
                box.center = mesh.bounds.center;
                box.size = mesh.bounds.size;

                BasicPowerConsumer power = root.AddComponent<BasicPowerConsumer>();
                SerializedObject powerSo = new(power);
                powerSo.FindProperty("_powerConsumption").floatValue = 0.5f;
                powerSo.ApplyModifiedPropertiesWithoutUndo();

                SerializedObject visual = new(root.GetComponent<ConsumerPowerVisual>());
                visual.FindProperty("_consumerBehaviour").objectReferenceValue = power;
                SerializedProperty renderers = visual.FindProperty("_renderers");
                renderers.arraySize = 1;
                renderers.GetArrayElementAtIndex(0).objectReferenceValue = renderer;
                visual.ApplyModifiedPropertiesWithoutUndo();

                MachineScreenVideo screen = root.AddComponent<MachineScreenVideo>();
                SerializedObject screenSo = new(screen);
                screenSo.FindProperty("_clip").objectReferenceValue = clip;
                screenSo.FindProperty("_renderer").objectReferenceValue = renderer;
                screenSo.FindProperty("_materialIndex").intValue = screenIndex;
                screenSo.FindProperty("_power").objectReferenceValue = power;
                screenSo.FindProperty("_litTemplate").objectReferenceValue = screenLit;
                screenSo.FindProperty("_offMaterial").objectReferenceValue = screenOff;
                screenSo.ApplyModifiedPropertiesWithoutUndo();

                CargoConsoleController controller = root.AddComponent<CargoConsoleController>();
                SerializedObject controllerSo = new(controller);
                controllerSo.FindProperty("_catalog").objectReferenceValue = catalog;
                controllerSo.FindProperty("_crate").objectReferenceValue = crate;
                controllerSo.FindProperty("_largeCrate").objectReferenceValue = largeCrate;
                controllerSo.ApplyModifiedPropertiesWithoutUndo();

                ImportedItemPrefab.WireExamine(root, "furniture.machines.supply.cargo_ordering_console", ExaminePath,
                    "Supply ordering console",
                    "The cargo bay's supply console. Order crates from the off-station supplier against the station budget; "
                    + "an order over the approval limit waits for a Head of Staff's ID. An approved crate arrives on the "
                    + "cargo pad after a short delay.");

                StorageContainerPrefabSetup.RebuildNetworkBehaviours(root.GetComponent<NetworkObject>());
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

        /// <summary>The lit screen's template: URP Unlit, so the CRT glows in a dark room. The component copies it per video.</summary>
        private static Material ScreenLitTemplate()
        {
            Material material = DB.LoadAssetAtPath<Material>(ScreenLitPath);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                DB.CreateAsset(material, ScreenLitPath);
            }

            material.SetColor("_BaseColor", Color.white);
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
#endif
