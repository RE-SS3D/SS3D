#if UNITY_EDITOR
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
    /// SS3D-Art's <c>HEPipes</c>, the connector port from <c>PipeMachinery.fbx</c>, and the thermomachine on a machine-frame
    /// stand-in until it has art.
    /// </summary>
    public static partial class AtmosInlineDeviceSetup
    {
        public const string HeatExchangePipeName = "AtmosPipesHeatExchange";
        public const string ConnectorPortName = "AtmosConnectorPort";
        public const string ThermomachineName = "AtmosThermomachine";

        private const string HeatExchangeModel = "Assets/Art/Models/Structures/Pipes/HEPipes.fbx";
        private const string MachineFrameModel = "Assets/Art/Models/Furniture/Machines/MachineFrame.fbx";
        private const string SurfaceTile = TileFolder + "SurfacePipeVariants/AtmosphericsPipesSurface.asset";

        /// <summary>Builds the heat-exchange pipe, the connector port and the thermomachine. Needs <see cref="Run"/>'s pump visuals.</summary>
        public static void BuildEngineDevices()
        {
            BuildHeatExchangePipe();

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

            BuildThermomachine();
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

        private static Mesh HeatExchangeMesh(string name)
        {
            foreach (Object asset in DB.LoadAllAssetsAtPath(HeatExchangeModel))
            {
                if (asset is Mesh mesh && mesh.name == name)
                    return mesh;
            }

            throw new System.ArgumentException($"{HeatExchangeModel} has no mesh named {name}");
        }

        private static void BuildThermomachine()
        {
            Mesh frame = null;
            foreach (Object asset in DB.LoadAllAssetsAtPath(MachineFrameModel))
            {
                if (asset is Mesh mesh && mesh.name == "MachineFrame")
                    frame = mesh;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(GasPumpPrefab);
            try
            {
                root.name = ThermomachineName;
                // No thermomachine art yet (plan art-sound): a machine frame over the pipe's end stands in.
                root.GetComponent<MeshFilter>().sharedMesh = frame;
                root.GetComponent<MeshCollider>().sharedMesh = frame;
                FitMaterials(root.GetComponent<MeshRenderer>(), frame);
                RemovePumpVisuals(root);
                Object.DestroyImmediate(root.GetComponent<AmbientLoopSource>());
                Object.DestroyImmediate(root.GetComponent<PumpInterfaceController>());
                Object.DestroyImmediate(root.GetComponent<AtmosPumpController>());

                BasicPowerConsumer power = root.GetComponent<BasicPowerConsumer>();
                var powerSo = new SerializedObject(power);
                // /tg/ BASE_MACHINE_ACTIVE_CONSUMPTION; Environment so it outlasts the emitters in a brownout (plan decision 13).
                powerSo.FindProperty("_powerConsumption").floatValue = 1f;
                powerSo.FindProperty("_channel").enumValueIndex = (int)PowerChannel.Environment;
                powerSo.ApplyModifiedPropertiesWithoutUndo();

                var machine = new SerializedObject(root.AddComponent<AtmosThermomachineController>());
                machine.FindProperty("_powerConsumer").objectReferenceValue = power;
                machine.FindProperty("_onIcon").objectReferenceValue = DB.LoadAssetAtPath<Sprite>(OpenIcon);
                machine.FindProperty("_offIcon").objectReferenceValue = DB.LoadAssetAtPath<Sprite>(ClosedIcon);
                machine.ApplyModifiedPropertiesWithoutUndo();

                ImportedItemPrefab.WireExamine(root, "structures.pipes.thermomachine", ExamineFolder + ThermomachineName + ".asset",
                    "Thermomachine", "A freezer that cools the gas in the pipe it ends. Set it on and it pulls its line toward 73 K.");
                SaveTilePrefab(root, ThermomachineName, TileLayer.FurnitureBase);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
#endif
