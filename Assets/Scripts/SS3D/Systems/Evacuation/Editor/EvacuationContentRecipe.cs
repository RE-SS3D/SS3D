using System;
using System.IO;
using FishNet.Object;
using SS3D.Data.AssetDatabases;
using SS3D.Editor.PrefabKit;
using SS3D.Systems.Cargo.Editor;
using SS3D.Systems.Comms;
using SS3D.Systems.Electricity;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.ScreenEffects;
using SS3D.Systems.Shuttles;
using SS3D.Systems.StructuralDamage.Editor;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
using UnityEditor;
using UnityEngine;
using AssetDatabase = UnityEditor.AssetDatabase;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Evacuation.Editor
{
    /// <summary>
    /// Tier-B recipe for the evacuation (Documents/architecture/systems/evacuation.md): the communications console, the
    /// shuttle's empty grid (its tiles come from <see cref="EvacShuttleBuilder.Template"/>) and
    /// <see cref="EvacuationSubSystem"/> on the network hub. Safe to rerun.
    /// </summary>
    public static class EvacuationContentRecipe
    {
        public const string ConsoleName = "CommunicationsConsole";
        public const string ConsolePath = "Assets/Content/WorldObjects/Furniture/Machines/General/CommunicationsConsole.prefab";
        public const string ShuttlePath = "Assets/Content/WorldObjects/World/Shuttles/EvacShuttle.prefab";

        private const string TileAssetPath = "Assets/Content/Data/TileMap/Resources/Furniture/Machines/General/CommunicationsConsole.asset";
        private const string ExaminePath = "Assets/Content/Data/Examine/String/Furniture/Machines/General/CommunicationsConsole.asset";
        private const string Template = "Assets/Content/WorldObjects/Furniture/Machines/Vendors/VendorHotDrinks.prefab";
        private const string Art = "Assets/Art/Models/Furniture/Machines/Computers/";
        private const string HubPath = "Assets/Resources/NetworkSystemsHub.prefab";

        /// <summary>The machine base the vending machine template keeps, as for the cargo console.</summary>
        private static readonly string[] KeptComponents =
        {
            nameof(MeshFilter), nameof(MeshRenderer), "NetworkObject", "NetworkObserver", "Selectable",
            "ElectricDeviceAdjacencyConnector", nameof(ConsumerPowerVisual), nameof(PlacedTileObject),
        };

        [MenuItem("SS3D/Evacuation/Build Content")]
        public static void BuildAll()
        {
            RegisterSounds();
            BuildConsole();
            // Stripping the template took its damage presentation off.
            StructuralIntegrityPrefabSetup.SetupAll();
            BuildShuttle();
            LightEngines();
            AddToHub();
            AssetDatabase.SaveAssets();
            Debug.Log("[EvacuationContentRecipe] Built the console, the shuttle and the hub's subsystem");
        }

        /// <summary>The announcer's clips for the shuttle (<see cref="CommsAudioTrackIds"/>) and its engines' (<see cref="EvacEngineAudio"/>). Safe to rerun.</summary>
        public static void RegisterSounds()
        {
            foreach (string name in new string[] { "ShuttleCalled", "ShuttleDocked", "ShuttleRecalled" })
                ImportedItemPrefab.RegisterSound("Assets/Art/Sound/UI/Comms/TG/" + name + ".ogg");
            foreach (string name in new string[] { "HyperspaceBegin", "HyperspaceProgress", "HyperspaceEnd" })
                ImportedItemPrefab.RegisterSound("Assets/Art/Sound/World/Shuttles/TG/" + name + ".ogg");
            AssetDatabase.SaveAssets();
        }

        private static void BuildConsole()
        {
            Mesh mesh = ImportedItemPrefab.BakeMesh(Art + "ClassicComputers.fbx", "ClassicComputerCommand",
                Art + "CommunicationsConsoleMesh.asset", false, out _, out Material[] source);
            Material screen = AssetDatabase.LoadAssetAtPath<Material>(Art + "StationComputerScreen.mat");
            Material[] materials = CargoRecipeKit.GameMaterials(source, screen);
            int screenIndex = Array.FindIndex(source, m => m != null && m.name.StartsWith("Monitor", StringComparison.Ordinal));
            if (screenIndex < 0 || screen == null)
                throw new InvalidOperationException("The console's model has no Monitor slot, or its screen material is missing");

            materials[screenIndex] = screen;

            ObjectAssetReference reference = CargoRecipeKit.RegisterPrefab(Template, ConsolePath, ConsoleName);
            GameObject root = PrefabUtility.LoadPrefabContents(ConsolePath);
            try
            {
                root.name = ConsoleName;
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

                root.AddComponent<AuthLogDeviceBehaviour>();
                root.AddComponent<CommsConsoleController>();
                ImportedItemPrefab.WireExamine(root, "furniture.machines.general.communications_console", ExaminePath,
                    "Communications console",
                    "The bridge's line to CentCom. A Command ID calls the emergency shuttle here, or recalls it while it is on its way.");
                PrefabUtility.SaveAsPrefabAsset(root, ConsolePath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            // As the cargo console's tile: it can be turned, broken and repaired, and bodies walk around it.
            TileObjectSo tile = CargoRecipeKit.EnsureTileObject(TileAssetPath, reference, TileLayer.FurnitureBase, 0f);
            tile.freeRotation = true;
            tile.structuralDamageEnabled = true;
            tile.blocksWalkers = true;
            tile.hasMechanism = true;
            Register(AssetDatabase.LoadAssetAtPath<GameObject>(ConsolePath));
        }

        private static void BuildShuttle()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ShuttlePath));
            GameObject root = new(Path.GetFileNameWithoutExtension(ShuttlePath));
            try
            {
                root.AddComponent<NetworkObject>();
                root.AddComponent<ShuttleGrid>();
                root.AddComponent<ShuttleDrive>();
                root.AddComponent<ShuttleDriveView>();
                root.AddComponent<GridCargo>();
                Register(PrefabUtility.SaveAsPrefabAsset(root, ShuttlePath));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>Gives the shuttle engines their burn, one flame at the blue disc in each cone's throat.</summary>
        public static void LightEngines()
        {
            foreach (string name in new string[] { "ShuttleEngine", "ShuttleEngineDark" })
            {
                string path = "Assets/Content/WorldObjects/Furniture/Machines/Engineering/" + name + ".prefab";
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    Mesh mesh = root.GetComponent<MeshFilter>().sharedMesh;
                    int disc = Array.FindIndex(root.GetComponent<MeshRenderer>().sharedMaterials, m => m.name == "PaletteEmission");
                    Bounds discs = mesh.GetSubMesh(disc).bounds;
                    // A light engine is two cones, one on the other; a dark one is a single cone.
                    int cones = Mathf.Max(1, Mathf.RoundToInt(mesh.bounds.size.y));
                    if (!root.TryGetComponent(out ShuttleEngineGlow glow))
                        glow = root.AddComponent<ShuttleEngineGlow>();
                    SerializedObject so = new(glow);
                    SerializedProperty throats = so.FindProperty("_throats");
                    throats.arraySize = cones;
                    for (int i = 0; i < cones; i++)
                    {
                        float height = cones == 1 ? discs.center.y : Mathf.Lerp(discs.min.y + discs.extents.x, discs.max.y - discs.extents.x, i);
                        throats.GetArrayElementAtIndex(i).vector3Value = new Vector3(discs.center.x, height, discs.max.z);
                    }

                    so.ApplyModifiedPropertiesWithoutUndo();
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }
        }

        private static void AddToHub()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(HubPath);
            try
            {
                if (!root.TryGetComponent(out EvacuationSubSystem evacuation))
                    evacuation = root.AddComponent<EvacuationSubSystem>();

                SerializedObject wired = new(evacuation);
                wired.FindProperty("_shuttlePrefab").objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<GameObject>(ShuttlePath).GetComponent<ShuttleGrid>();
                wired.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, HubPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void Register(GameObject prefab)
        {
            if (!NetworkPrefabRegistration.Register(prefab.GetComponent<NetworkObject>()))
                throw new InvalidOperationException("No " + NetworkPrefabRegistration.DefaultPrefabObjectsPath);
        }
    }
}
