using System.Collections;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Electricity;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Tile.MapEditor.Gases;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: with the round paused by the open map editor, a placed cable and a removed pipe join their networks at
    // once, so the Power and Atmos views and Map Check follow an edit without Step or Resume, and a pipe laid behind a pump
    // joins it (its inlet cap shows); the Real Lighting button toggles · Not cheaper because: the
    // editor's pause, the paused simulation channels and the hub's settle only meet in a running session
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.MapEditor)]
    public class MapEditorPausedEditScenarios : ScenarioFixture
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly Vector3 Cell = new(3f, 0f, 2f);
        private const string Active = "map-editor-icon-btn--active";
        private static readonly Vector3 PumpCell = new(3f, 0f, 5f);

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        [UnityTest]
        public IEnumerator EditsUnderTheEditorsPause_JoinTheirNetworksAtOnce()
        {
            ChangesRoom = true;
            MapEditorSubSystem editor = SubSystems.Get<MapEditorSubSystem>();
            ElectricitySubSystem electricity = SubSystems.Get<ElectricitySubSystem>();
            AtmosSubSystem atmos = SubSystems.Get<AtmosSubSystem>();
            FieldInfo graphDirty = typeof(ElectricitySubSystem).GetField("_graphIsDirty", Private);
            MethodInfo setActive = typeof(MapEditorSubSystem).GetMethod("SetActive", Private);

            setActive.Invoke(editor, new object[] { true });
            try
            {
                yield return WaitFor(() => electricity.SimulationPaused && atmos.SimulationPaused, "opening the editor pauses the round");

                Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject((TileObjectSo)Tiles.GetAsset("Cables"), Cell, Direction.North,
                    true, false, false, out _), "The cable places");
                yield return WaitFor(() => !(bool)graphDirty.GetValue(electricity), "the power graph rebuilds under the pause");

                Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject((TileObjectSo)Tiles.GetAsset("AtmosPipesSupply"), Cell,
                    Direction.North, true, false, false, out _), "The pipe places");
                yield return null;
                int topology = atmos.PipeRegistry.TopologyVersion;
                Tiles.CurrentMap.ClearTileObject(Cell, TileLayer.PipeLeft, Direction.North);
                yield return WaitFor(() => atmos.PipeRegistry.TopologyVersion != topology, "the removed pipe leaves its network under the pause");

                Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject((TileObjectSo)Tiles.GetAsset("GasPump"), PumpCell, Direction.North,
                    true, false, false, out _), "The pump places");
                yield return null;
                AtmosPumpController pump = FindPumpAt(PumpCell);
                Assert.IsNotNull(pump, "The placed pump is found");
                Assert.IsFalse(pump.InletJoined, "Nothing is behind the pump yet");
                Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject((TileObjectSo)Tiles.GetAsset("AtmosPipesSurface"), PumpCell + Vector3.back,
                    Direction.North, true, false, false, out _), "The pipe behind the pump places");
                yield return WaitFor(() => pump.InletJoined, "the pump joins the pipe laid behind it under the pause");
                Transform inletCap = pump.transform.Find("InletCap");
                Assert.IsNotNull(inletCap, "The pump has an inlet cap");
                yield return WaitFor(() => inletCap.gameObject.activeSelf, "the pump's inlet cap shows");
                Assert.IsTrue(atmos.SimulationPaused && electricity.SimulationPaused, "Nothing resumed the round");

                Assert.IsTrue(editor.TryGetComponent(out UnityEngine.UIElements.UIDocument document), "The editor has its document");
                var realLighting = UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Button>(document.rootVisualElement, "systems-view-real-lighting");
                Assert.IsNotNull(realLighting, "Real Lighting sits beside the view toggles");
                Assert.IsFalse(realLighting.ClassListContains(Active), "The editor opens fullbright");
                Press(realLighting);
                Assert.IsTrue(realLighting.ClassListContains(Active), "The button turns real lighting on");
                Press(realLighting);
                Assert.IsFalse(realLighting.ClassListContains(Active), "and off again");
            }
            finally
            {
                if (editor.IsActive)
                    setActive.Invoke(editor, new object[] { false });
            }
        }

        // Guards: a client that opens its map editor asks for the gas clouds and is sent every one, so it catches up on what
        // it missed (MapEditorGasClouds.AskForAll) · Not cheaper because: the ask and the answer are FishNet broadcasts,
        // which only an authenticated client and a running server exchange
        [UnityTest]
        public IEnumerator OpeningTheEditor_BringsBackTheGasCloudsTheClientMissed()
        {
            ChangesRoom = true;
            MapEditorSubSystem editor = SubSystems.Get<MapEditorSubSystem>();
            MapEditorGasSession session = SubSystems.Get<MapEditorGasSession>();
            MethodInfo setActive = typeof(MapEditorSubSystem).GetMethod("SetActive", Private);
            Vector2Int tile = MapEditorGasCloudStore.TileOf(Cell);

            setActive.Invoke(editor, new object[] { true });
            try
            {
                Assert.AreEqual(5f, session.Gases.ServerAddToCloud(Cell, "nitrogen", 5f), 0.001f, "The cloud is placed");
                yield return WaitFor(() => session.Clouds.TryGetAt(tile, out _, out _), "the client is told of the new cloud");

                setActive.Invoke(editor, new object[] { false });
                // Longer than the server waits between two answers to one client.
                yield return Hold(2.5f);
                session.Clouds.Apply(new MapEditorGasCloudsMessage { IsAll = true });
                Assert.AreEqual(0, session.Clouds.Count, "The client has lost track of the clouds");

                setActive.Invoke(editor, new object[] { true });
                yield return WaitFor(() => session.Clouds.TryGetAt(tile, out _, out float moles) && Mathf.Approximately(moles, 5f),
                    "opening the editor brings the cloud back");
            }
            finally
            {
                session.Gases.ServerRemoveCloud(Cell, out _);
                if (editor.IsActive)
                    setActive.Invoke(editor, new object[] { false });
            }
        }

        private static void Press(UnityEngine.UIElements.Button button)
        {
            using var submit = UnityEngine.UIElements.NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        private static AtmosPumpController FindPumpAt(Vector3 cell)
        {
            foreach (AtmosPumpController pump in Object.FindObjectsByType<AtmosPumpController>(FindObjectsSortMode.None))
            {
                Vector3 at = pump.transform.position;
                if (Mathf.Approximately(at.x, cell.x) && Mathf.Approximately(at.z, cell.z))
                    return pump;
            }

            return null;
        }
    }
}
