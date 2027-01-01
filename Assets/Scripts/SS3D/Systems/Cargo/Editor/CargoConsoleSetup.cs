#if UNITY_EDITOR
using System;
using FishNet.Object;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Computers;
using SS3D.Systems.Electricity;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Cargo.Editor
{
    /// <summary>
    /// Tier-B recipe for the cargo ordering console (cargo.md §2), run by <see cref="CargoContentPrefabRecipes"/> after the
    /// catalog. The model is Eiko's retro Cargo Computer (<c>ClassicComputers.fbx</c> from
    /// <c>Tools/export_classic_computers.py</c>), whose Monitor slot plays the supply screen video
    /// (<c>Art/Videos/Consoles/ConsoleSupply.webm</c>) through <see cref="MachineScreenVideo"/>. The prefab is a copy of a
    /// vending machine stripped to its machine base (networked tile object, selectable, power connection and light
    /// dimming), with a box collider so interaction needs reach, a <see cref="BasicPowerConsumer"/> (the console reads
    /// that one), what makes a station computer one (copied from <c>StationComputer.prefab</c>, with its card and disk slots)
    /// and a <see cref="CargoConsole"/> pointing at the catalog. Registered as a furniture-layer
    /// tile object so the map editor and station JSON can place it. Idempotent.
    /// </summary>
    public static class CargoConsoleSetup
    {
        public const string Name = "CargoOrderingConsole";
        public const string PrefabPath = "Assets/Content/WorldObjects/Furniture/Machines/Supply/CargoOrderingConsole.prefab";
        public const string TileAssetPath = "Assets/Content/Data/TileMap/Resources/Furniture/Machines/Supply/CargoOrderingConsole.asset";

        private const string Template = "Assets/Content/WorldObjects/Furniture/Machines/Vendors/VendorHotDrinks.prefab";
        private const string ComputerTemplate = "Assets/Content/WorldObjects/Furniture/Machines/General/StationComputer.prefab";
        private const string ScreenType = "StationComputerController";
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

        public static ObjectAssetReference SetupAll()
        {
            SupplyCatalog catalog = DB.LoadAssetAtPath<SupplyCatalog>(SupplyCatalogSetup.CatalogPath);
            if (catalog == null)
            {
                throw new InvalidOperationException("Missing supply catalog " + SupplyCatalogSetup.CatalogPath + " (SupplyCatalogSetup)");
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

                MeshRenderer renderer = ImportedItemPrefab.SetMesh(root, mesh, materials);

                // Without a collider the interaction point never resolves and the range check passes from anywhere
                // (machine-interface map, Pitfalls).
                BoxCollider box = root.AddComponent<BoxCollider>();
                box.center = mesh.bounds.center;
                box.size = mesh.bounds.size;

                BasicPowerConsumer power = root.AddComponent<BasicPowerConsumer>();
                SerializedObject powerSo = new(power);
                powerSo.FindProperty("_powerConsumption").floatValue = 0.5f;
                powerSo.ApplyModifiedPropertiesWithoutUndo();

                ImportedItemPrefab.WirePowerVisual(root, power, renderer);

                MachineScreenVideo screen = root.AddComponent<MachineScreenVideo>();
                SerializedObject screenSo = new(screen);
                screenSo.FindProperty("_clip").objectReferenceValue = clip;
                screenSo.FindProperty("_renderer").objectReferenceValue = renderer;
                screenSo.FindProperty("_materialIndex").intValue = screenIndex;
                screenSo.FindProperty("_power").objectReferenceValue = power;
                screenSo.FindProperty("_litTemplate").objectReferenceValue = screenLit;
                screenSo.FindProperty("_offMaterial").objectReferenceValue = screenOff;
                screenSo.ApplyModifiedPropertiesWithoutUndo();

                AddComputer(root);
                SerializedObject console = new(root.AddComponent<CargoConsole>());
                console.FindProperty("_catalog").objectReferenceValue = catalog;
                console.ApplyModifiedPropertiesWithoutUndo();

                ImportedItemPrefab.WireExamine(root, "furniture.machines.supply.cargo_ordering_console", ExaminePath,
                    "Supply ordering console",
                    "The cargo bay's supply console. Cargo orders crates from the off-station supplier on its own budget; "
                    + "anyone else's order waits for Cargo's approval. What is in the cart is paid for and comes on "
                    + "the cargo shuttle, which also takes away what Cargo sells.");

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

        /// <summary>The station computer's parts: its slots, each on a child of its own, the computer itself and its screen.</summary>
        private static void AddComputer(GameObject root)
        {
            GameObject template = DB.LoadAssetAtPath<GameObject>(ComputerTemplate);
            SerializedObject from = new(template.GetComponent<DeviceSlots>());
            SerializedObject slots = new(root.AddComponent<DeviceSlots>());
            foreach (string slot in new string[] { "_cardSlot", "_diskSlot" })
            {
                Component original = (Component)from.FindProperty(slot).objectReferenceValue;
                GameObject copy = UnityEngine.Object.Instantiate(original.gameObject, root.transform);
                copy.name = original.name;
                slots.FindProperty(slot).objectReferenceValue = copy.GetComponent(original.GetType());
            }

            slots.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.CopySerialized(template.GetComponent<ComputerDevice>(), root.AddComponent<ComputerDevice>());

            // The screen is of an assembly this one doesn't know.
            Component screen = template.GetComponent(ScreenType);
            Component shown = root.AddComponent(screen.GetType());
            EditorUtility.CopySerialized(screen, shown);
            SerializedObject label = new(shown);
            label.FindProperty("_modelLabel").stringValue = "SUPPLY";
            label.ApplyModifiedPropertiesWithoutUndo();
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
