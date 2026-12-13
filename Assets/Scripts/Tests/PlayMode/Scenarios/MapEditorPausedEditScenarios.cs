using System.Collections;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Electricity;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: with the round paused by the open map editor, a placed cable and a removed pipe join their networks at
    // once, so the Power and Atmos views and Map Check follow an edit without Step or Resume · Not cheaper because: the
    // editor's pause, the paused simulation channels and the hub's settle only meet in a running session
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.MapEditor)]
    public class MapEditorPausedEditScenarios : ScenarioFixture
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly Vector3 Cell = new(3f, 0f, 2f);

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
                Assert.IsTrue(atmos.SimulationPaused && electricity.SimulationPaused, "Nothing resumed the round");
            }
            finally
            {
                if (editor.IsActive)
                    setActive.Invoke(editor, new object[] { false });
            }
        }
    }
}
