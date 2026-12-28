using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Visualization;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests.Atmospherics
{
    public class AtmosChunkPatchBuilderTests
    {
        private List<GameObject> _instantiated;

        [SetUp]
        public void SetUp() => _instantiated = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _instantiated)
                Object.DestroyImmediate(go);
            _instantiated.Clear();
        }

        [Test]
        public void ChunkPatchBuilder_PressureAndTemperatureMatchSimulation()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using var simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, 2, out int mapId);

            var coord = AtmosTestFixtures.InteriorCoord(mapId, 2);
            simulation.SetTemperature(coord, 850f);

            var builder = new AtmosChunkPatchBuilder();
            Assert.IsTrue(simulation.TryGetChunkIndex(Vector2Int.zero, out int chunkIndex));
            AtmosChunkPatch patch = builder.Build(simulation, chunkIndex);

            Assert.IsTrue(simulation.TryGetCellDebugInfo(coord, out AtmosCellDebugInfo info));
            int local = LocalIndex(coord);

            Assert.That(patch.Pressure[local], Is.EqualTo(info.Pressure).Within(0.01f));
            Assert.That(patch.Temperature[local], Is.EqualTo(info.Temperature).Within(0.01f));
            Assert.AreEqual(AtmosCellVisualEncoding.EncodeMask(info.State), patch.Mask[local]);
        }

        [Test]
        public void ChunkPatchBuilder_SendsACellsVapourAndSmoke_OutsideTheComposition()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using var simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, 2, out int mapId);

            var coord = AtmosTestFixtures.InteriorCoord(mapId, 2);
            var builder = new AtmosChunkPatchBuilder();
            Assert.IsTrue(simulation.TryGetChunkIndex(Vector2Int.zero, out int chunkIndex));
            Color32 before = builder.Build(simulation, chunkIndex).Composition[LocalIndex(coord)];
            simulation.DebugAddMoles(coord, AtmosConstants.WaterVapour, 2f);
            simulation.DebugAddMoles(coord, AtmosConstants.TobaccoSmoke, 0.5f);
            AtmosChunkPatch patch = builder.Build(simulation, chunkIndex);

            Assert.AreEqual(20, patch.Haze[LocalIndex(coord)] & 0xFF, "2 mol of vapour in 0.1 mol steps");
            Assert.AreEqual(50, patch.Haze[LocalIndex(coord)] >> 8, "half a mole of smoke in 0.01 mol steps");
            Assert.AreEqual(before, patch.Composition[LocalIndex(coord)], "the core four's shares");
        }

        [Test]
        public void ChunkPatchBuilder_FireMatchesSimulationBurnIntensity()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using var simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, 1, out int mapId);

            var coord = AtmosTestFixtures.InteriorCoord(mapId, 1);
            AtmosTestFixtures.IgnitePlasmaFire(simulation, coord, plasmaMoles: 10f, oxygenMoles: 40f);
            simulation.Tick(AtmosConstants.TickInterval);

            var builder = new AtmosChunkPatchBuilder();
            Assert.IsTrue(simulation.TryGetChunkIndex(Vector2Int.zero, out int chunkIndex));
            AtmosChunkPatch patch = builder.Build(simulation, chunkIndex);

            Assert.IsTrue(simulation.TryGetCellDebugInfo(coord, out AtmosCellDebugInfo info));
            int local = LocalIndex(coord);

            Assert.That(patch.FireIntensity[local], Is.EqualTo(info.BurnIntensity).Within(0.01f));
        }

        [Test]
        public void AFireThatWentOut_FadesAsFading_ThenStops()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using var simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, 1, out int mapId);

            var coord = AtmosTestFixtures.InteriorCoord(mapId, 1);
            AtmosTestFixtures.IgnitePlasmaFire(simulation, coord, plasmaMoles: 10f, oxygenMoles: 40f);
            simulation.Tick(AtmosConstants.TickInterval);

            var builder = new AtmosChunkPatchBuilder();
            Assert.IsTrue(simulation.TryGetChunkIndex(Vector2Int.zero, out int chunkIndex));
            int local = LocalIndex(coord);
            float burning = builder.Build(simulation, chunkIndex).FireIntensity[local];
            Assert.Greater(burning, 0.02f);
            Assert.IsFalse(AtmosChunkPatch.IsSet(builder.FadingCells, local), "still burning");

            simulation.DebugAddMoles(coord, AtmosConstants.Plasma, -simulation.GetMoles(coord, AtmosConstants.Plasma));
            simulation.Tick(AtmosConstants.TickInterval);
            float fading = builder.Build(simulation, chunkIndex).FireIntensity[local];
            Assert.That(fading, Is.LessThan(burning).And.GreaterThan(0f));
            Assert.IsTrue(AtmosChunkPatch.IsSet(builder.FadingCells, local), "the fade has to be sent");

            for (int i = 0; i < 200 && AtmosChunkPatch.IsSet(builder.FadingCells, local); i++)
                fading = builder.Build(simulation, chunkIndex).FireIntensity[local];

            Assert.AreEqual(0f, fading, "out, and sent as out");
            Assert.IsFalse(AtmosChunkPatch.IsSet(builder.FadingCells, local));
        }

        private static int LocalIndex(TileCoord coord) => coord.Grid.y * AtmosConstants.ChunkSize + coord.Grid.x;
    }
}
