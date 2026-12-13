#if UNITY_EDITOR
using System.Linq;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Audio;
using SS3D.Systems.Electricity;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using SS3D.UI.MachineInterface;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Atmospherics.Editor
{
    /// <summary>
    /// The supermatter loop's pipe pieces (atmospherics.md §6, plan <c>prefab-recipes</c>): the heat-exchange pipe from
    /// SS3D-Art's <c>HEPipes</c>, the connector port from <c>PipeMachinery.fbx</c>, and the freezer and heater from
    /// <c>AtmosThermalMachinery.fbx</c>.
    /// </summary>
    public static partial class AtmosInlineDeviceSetup
    {
        public const string HeatExchangePipeName = "AtmosPipesHeatExchange";
        public const string ConnectorPortName = "AtmosConnectorPort";
        public const string FreezerName = "AtmosFreezer";
        public const string HeaterName = "AtmosHeater";
        public const string JunctionName = "AtmosPipesHeatExchangeJunction";

        private const string HeatExchangeModel = "Assets/Art/Models/Structures/Pipes/HEPipes.fbx";
        private const string JunctionModel = "Assets/Art/Models/Structures/Pipes/HEPipeMerger.fbx";
        private const string ThermalModel = "Assets/Art/Models/Structures/Pipes/AtmosThermalMachinery.fbx";
        private const string SurfaceTile = TileFolder + "SurfacePipeVariants/AtmosphericsPipesSurface.asset";

        /// <summary>Builds the heat-exchange pipe, the connector port and the thermomachines. Needs <see cref="Run"/>'s pump visuals.</summary>
        public static void BuildEngineDevices()
        {
            BuildHeatExchangePipe();
            BuildHeatExchangeJunction();

            GameObject port = PrefabUtility.LoadPrefabContents(GasPumpPrefab);
            try
            {
                port.name = ConnectorPortName;
                ShowMesh(port, "ConnectorPort");
                // The pipe joins from behind (AtmosUnaryDeviceBase): the pump's inlet stub stays, always shown, to say
                // where, and its placement arrow points away from it (owner, 2026-12-13: no direction indicator).
                Object.DestroyImmediate(port.transform.Find(OutletCap).gameObject);
                port.transform.Find(InletCap).gameObject.SetActive(true);
                RemovePumpParts(port);
                Object.DestroyImmediate(port.GetComponent<AtmosPumpController>());
                port.AddComponent<AtmosConnectorPort>();
                ImportedItemPrefab.WireExamine(port, "structures.pipes.connector_port", ExamineFolder + ConnectorPortName + ".asset",
                    "Connector Port", "For connecting portables devices related to atmospherics control. Wrench a canister on it.");
                // On the pipe layer: the canister standing on it is furniture, and CanisterPortFastener looks here.
                SaveTilePrefab(port, ConnectorPortName);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(port);
            }

            // As the HE pipe: nothing breaks the pipe layer yet.
            TileObjectSo portTile = DB.LoadAssetAtPath<TileObjectSo>(TileFolder + ConnectorPortName + ".asset");
            portTile.indestructible = true;
            EditorUtility.SetDirty(portTile);

            BuildThermomachines();
            DB.SaveAssets();
        }

        private static void BuildHeatExchangePipe()
        {
            string path = PipeFolder + HeatExchangePipeName + ".prefab";
            Mesh i = HeatExchangeMesh("HEPipeI");
            GameObject root = PrefabUtility.LoadPrefabContents(SurfacePipePrefab);
            try
            {
                root.name = HeatExchangePipeName;
                root.GetComponent<MeshFilter>().sharedMesh = i;
                var connector = new SerializedObject(root.GetComponent<SimpleAdjacencyConnector>());
                SerializedProperty shapes = connector.FindProperty("simpleAdjacency");
                shapes.FindPropertyRelative("o").objectReferenceValue = i;
                shapes.FindPropertyRelative("u").objectReferenceValue = i;
                shapes.FindPropertyRelative("i").objectReferenceValue = i;
                shapes.FindPropertyRelative("l").objectReferenceValue = HeatExchangeMesh("HEPipeL");
                shapes.FindPropertyRelative("t").objectReferenceValue = HeatExchangeMesh("HEPipeT");
                shapes.FindPropertyRelative("x").objectReferenceValue = HeatExchangeMesh("HEPipeX");
                connector.ApplyModifiedPropertiesWithoutUndo();
                if (!root.TryGetComponent(out HeatExchangePipe _))
                    root.AddComponent<HeatExchangePipe>();

                ImportedItemPrefab.WireExamine(root, "structures.pipes.heat_exchange", ExamineFolder + HeatExchangePipeName + ".asset",
                    "Heat Exchange Pipe", "A pipe that trades its gas's heat with the room it runs through, or with space.");
                ClearAssetReference(root);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            var surface = DB.LoadAssetAtPath<TileObjectSo>(SurfaceTile);
            TileObjectSo tile = RegisterTileObject(HeatExchangePipeName, path, TileLayer.PipeSurface);
            tile.genericType = surface.genericType;
            tile.specificType = surface.specificType;
            tile.placementYOffset = surface.placementYOffset;
            // Structural damage doesn't reach the pipe layers yet, and the audit's undamageable list takes no new names.
            tile.indestructible = true;
            EditorUtility.SetDirty(tile);
        }

        /// <summary>
        /// The heat-exchange junction (SS3D-Art <c>HEPipeMerger</c>): a Surface pipe whose front end takes a heat-exchange
        /// pipe and back end a plain one (<see cref="HeatExchangeJunction"/>). Its mesh keeps the way it was placed.
        /// </summary>
        private static void BuildHeatExchangeJunction()
        {
            string path = PipeFolder + JunctionName + ".prefab";
            DB.ImportAsset(JunctionModel, ImportAssetOptions.ForceSynchronousImport);
            Mesh merger = DB.LoadAllAssetsAtPath(JunctionModel).OfType<Mesh>().First(m => m.name == "HEPipeMerger");
            GameObject root = PrefabUtility.LoadPrefabContents(SurfacePipePrefab);
            try
            {
                root.name = JunctionName;
                root.GetComponent<MeshFilter>().sharedMesh = merger;
                Object.DestroyImmediate(root.GetComponent<SimpleAdjacencyConnector>());
                // A plain pipe has one facing; the junction's says which end takes the heat-exchange pipe.
                Object.DestroyImmediate(root.GetComponent<SS3D.Systems.Tile.TileMapCreator.CustomGhostTileObjectRotation>());
                var connector = new SerializedObject(root.AddComponent<HeatExchangeJunctionConnector>());
                SerializedProperty shapes = connector.FindProperty("simpleAdjacency");
                foreach (string shape in new[] { "o", "u", "i", "l", "t", "x" })
                    shapes.FindPropertyRelative(shape).objectReferenceValue = merger;
                connector.ApplyModifiedPropertiesWithoutUndo();
                root.AddComponent<HeatExchangeJunction>();

                ImportedItemPrefab.WireExamine(root, "structures.pipes.heat_exchange_junction", ExamineFolder + JunctionName + ".asset",
                    "Heat Exchange Junction", "Joins a heat-exchange run to an insulated pipe: the flat end takes the heat-exchange pipe.");
                ClearAssetReference(root);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            var surface = DB.LoadAssetAtPath<TileObjectSo>(SurfaceTile);
            TileObjectSo tile = RegisterTileObject(JunctionName, path, TileLayer.PipeSurface);
            tile.genericType = surface.genericType;
            tile.specificType = surface.specificType;
            tile.placementYOffset = surface.placementYOffset;
            tile.indestructible = true;
            EditorUtility.SetDirty(tile);
        }

        private static Mesh HeatExchangeMesh(string name)
        {
            foreach (Object asset in DB.LoadAllAssetsAtPath(HeatExchangeModel))
            {
                if (asset is Mesh mesh && mesh.name == name)
                    return mesh;
            }

            throw new System.ArgumentException($"{HeatExchangeModel} has no mesh named {name}");
        }

        /// <summary>
        /// /tg/'s freezer and heater subtypes: one machine, set either way, that starts at its coldest or hottest target. Each
        /// has its own model, and the status strip on top lights as the pumps' does.
        /// </summary>
        public static void BuildThermomachines()
        {
            BuildThermomachine(FreezerName, AtmosThermomachine.MinTargetTemperature, "Freezer",
                "Cools the gas in the pipe it ends. Set it on and it pulls its line toward its target, as low as 73 K.");
            BuildThermomachine(HeaterName, AtmosThermomachine.MaxTargetTemperature, "Heater",
                "Heats the gas in the pipe it ends. Set it on and it pulls its line toward its target, as high as 573 K.");
        }

        /// <summary>
        /// The model's <c>&lt;name&gt;Fan</c> child (only the freezer has one), placed where the FBX puts it, with an
        /// <see cref="AtmosFanSpin"/> that turns it while the machine moves heat.
        /// </summary>
        private static void AddFan(GameObject root, string name)
        {
            string fanName = name + "Fan";
            Transform existing = root.transform.Find(fanName);
            if (existing != null)
                Object.DestroyImmediate(existing.gameObject);

            Transform source = null;
            Mesh mesh = null;
            foreach (Object asset in DB.LoadAllAssetsAtPath(ThermalModel))
            {
                if (asset is Transform node && node.name == fanName)
                    source = node;
                if (asset is Mesh found && found.name == fanName)
                    mesh = found;
            }

            if (source == null || mesh == null)
                return;

            var fan = new GameObject(fanName);
            fan.transform.SetParent(root.transform, false);
            fan.transform.localPosition = source.localPosition;
            fan.transform.localRotation = source.localRotation;
            fan.AddComponent<MeshFilter>().sharedMesh = mesh;
            fan.AddComponent<MeshRenderer>().sharedMaterial = root.GetComponent<MeshRenderer>().sharedMaterial;
            fan.AddComponent<AtmosFanSpin>();
        }

        private static void BuildThermomachine(string name, float target, string title, string description)
        {
            Mesh body = null;
            foreach (Object asset in DB.LoadAllAssetsAtPath(ThermalModel))
            {
                if (asset is Mesh mesh && mesh.name == name)
                    body = mesh;
            }

            if (body == null)
                throw new System.ArgumentException($"{ThermalModel} has no mesh named {name}");

            GameObject root = PrefabUtility.LoadPrefabContents(GasPumpPrefab);
            try
            {
                root.name = name;
                root.GetComponent<MeshFilter>().sharedMesh = body;
                root.GetComponent<MeshCollider>().sharedMesh = body;
                FitMaterials(root.GetComponent<MeshRenderer>(), body);
                RemovePumpVisuals(root);
                AddFan(root, name);
                Object.DestroyImmediate(root.GetComponent<AmbientLoopSource>());
                Object.DestroyImmediate(root.GetComponent<PumpInterfaceController>());
                root.AddComponent<ThermomachineInterfaceController>();
                Object.DestroyImmediate(root.GetComponent<AtmosPumpController>());

                BasicPowerConsumer power = root.GetComponent<BasicPowerConsumer>();
                var powerSo = new SerializedObject(power);
                // /tg/ BASE_MACHINE_ACTIVE_CONSUMPTION; Environment so it outlasts the emitters in a brownout (plan decision 13).
                powerSo.FindProperty("_powerConsumption").floatValue = 1f;
                powerSo.FindProperty("_channel").enumValueIndex = (int)PowerChannel.Environment;
                powerSo.ApplyModifiedPropertiesWithoutUndo();

                var machine = new SerializedObject(root.AddComponent<AtmosThermomachineController>());
                machine.FindProperty("_powerConsumer").objectReferenceValue = power;
                machine.FindProperty("_defaultTargetTemperature").floatValue = target;
                machine.ApplyModifiedPropertiesWithoutUndo();

                ImportedItemPrefab.WireExamine(root, "structures.pipes." + title.ToLowerInvariant(), ExamineFolder + name + ".asset",
                    title, description);
                // On the pipe layer, as the connector port: a pipe can't sit under it, and the run behind draws into its port.
                SaveTilePrefab(root, name, TileLayer.PipeSurface, MachineTileFolder);
                TileObjectSo tile = DB.LoadAssetAtPath<TileObjectSo>(MachineTileFolder + name + ".asset");
                tile.indestructible = true;
                EditorUtility.SetDirty(tile);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
#endif
