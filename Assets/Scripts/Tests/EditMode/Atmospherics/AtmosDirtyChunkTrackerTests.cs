using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Visualization;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests.Atmospherics
{
    public class AtmosDirtyChunkTrackerTests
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
        public void DirtyChunkTracker_NotDirtyWhenNothingChangedBetweenUpdates()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using var simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, 2, out _);

            using var tracker = new AtmosDirtyChunkTracker();
            var buffer = new List<int>();

            // First update establishes the baseline; everything reads as "changed" from the
            // zeroed-out previous state.
            tracker.Update(simulation);
            tracker.ConsumeDirtyChunks(buffer);

            tracker.Update(simulation);
            tracker.ConsumeDirtyChunks(buffer);

            Assert.IsEmpty(buffer);
        }

        [Test]
        public void DirtyChunkTracker_AfterTick_ScansActiveCellsOnly_StaysCleanWhenSettled()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using var simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, 2, out _);

            // Populate ActiveCells the same way production does before NetworkSync.
            simulation.Tick(AtmosConstants.TickInterval);
            Assert.Greater(simulation.ActiveCellCount, 0);

            using var tracker = new AtmosDirtyChunkTracker();
            var buffer = new List<int>();
            tracker.Update(simulation);
            tracker.ConsumeDirtyChunks(buffer);

            tracker.Update(simulation);
            tracker.ConsumeDirtyChunks(buffer);

            Assert.IsEmpty(buffer);
        }

        [Test]
        public void DirtyChunkTracker_MarksChunkDirtyWhenVapourCrossesTheHaze_UnderThePressureEpsilon()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using var simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, 2, out int mapId);
            TileCoord coord = AtmosTestFixtures.InteriorCoord(mapId, 2);

            using var tracker = new AtmosDirtyChunkTracker();
            var buffer = new List<int>();
            tracker.Update(simulation);
            tracker.ConsumeDirtyChunks(buffer);

            // 0.3 mol is about 0.3 kPa in a cell: no pressure, temperature or composition move, but the haze shows.
            simulation.DebugAddMoles(coord, AtmosConstants.WaterVapour, AtmosCellVisualEncoding.VapourHazeMoles + 0.05f);
            tracker.Update(simulation);
            tracker.ConsumeDirtyChunks(buffer);

            Assert.AreEqual(1, buffer.Count);
        }

        [Test]
        public void DirtyChunkTracker_MarksChunkDirtyWhenSmokeThickensOrGoes_UnderThePressureEpsilon()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using var simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, 2, out int mapId);
            TileCoord coord = AtmosTestFixtures.InteriorCoord(mapId, 2);

            using var tracker = new AtmosDirtyChunkTracker();
            var buffer = new List<int>();
            int MarkedBy(GasId gas, float moles)
            {
                simulation.DebugAddMoles(coord, gas, moles);
                tracker.Update(simulation);
                tracker.ConsumeDirtyChunks(buffer);
                return buffer.Count;
            }

            tracker.Update(simulation);
            tracker.ConsumeDirtyChunks(buffer);

            // A tenth of a mole is about 0.1 kPa in a cell: as much of any other gas goes unnoticed, so only the haze can tell.
            Assert.AreEqual(0, MarkedBy(AtmosConstants.Nitrogen, 0.1f), "as much nitrogen");
            Assert.AreEqual(1, MarkedBy(AtmosConstants.TobaccoSmoke, 0.1f), "it thickens");
            Assert.AreEqual(1, MarkedBy(AtmosConstants.TobaccoSmoke, -0.1f), "it goes");
        }

        [Test]
        public void SmokeHaze_IsWorthSending_EveryTwoStepsAndAsTheLastOfItGoes()
        {
            Assert.IsFalse(AtmosCellVisualEncoding.HazeMoved(Smoke(0.10f), Smoke(0.11f)), "a step");
            Assert.IsTrue(AtmosCellVisualEncoding.HazeMoved(Smoke(0.10f), Smoke(0.12f)), "two");
            Assert.IsTrue(AtmosCellVisualEncoding.HazeMoved(Smoke(0.01f), Smoke(0f)), "the last of it");
            Assert.IsTrue(AtmosCellVisualEncoding.HazeMoved(0, 1), "any step of vapour");
        }

        [Test]
        public void DirtyChunkTracker_MarksChunkDirtyWhenTemperatureChangesMeaningfully()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using var simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, 2, out int mapId);
            TileCoord coord = AtmosTestFixtures.InteriorCoord(mapId, 2);

            using var tracker = new AtmosDirtyChunkTracker();
            var buffer = new List<int>();
            tracker.Update(simulation);
            tracker.ConsumeDirtyChunks(buffer);

            simulation.SetTemperature(coord, 850f);
            tracker.Update(simulation);
            tracker.ConsumeDirtyChunks(buffer);

            Assert.Contains(0, buffer);
        }

        // One gas's share moves and nothing else does: as many moles, at the same temperature, so the same pressure.
        [TestCase(0.05f, true)]
        [TestCase(0.001f, false)]
        public void DirtyChunkTracker_GasSwappedForAnother_MarksTheChunk_OncePastTheThreshold(float share, bool marked)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using var simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, 2, out int mapId);
            TileCoord coord = AtmosTestFixtures.InteriorCoord(mapId, 2);
            Assert.IsTrue(simulation.TryGetCellIndex(coord, out int cell));

            using var tracker = new AtmosDirtyChunkTracker();
            var buffer = new List<int>();
            tracker.Update(simulation);
            tracker.ConsumeDirtyChunks(buffer);

            float pressure = simulation.GetCellPressure(cell);
            float swapped = simulation.GetCellMoles(cell) * share;
            simulation.DebugAddMoles(coord, AtmosConstants.Nitrogen, -swapped);
            simulation.DebugAddMoles(coord, AtmosConstants.CarbonDioxide, swapped);
            Assert.That(simulation.GetCellPressure(cell), Is.EqualTo(pressure).Within(0.05f), "only the mix changed");
            tracker.Update(simulation);
            tracker.ConsumeDirtyChunks(buffer);

            Assert.That(buffer, marked ? Does.Contain(0) : Is.Empty);
        }

        [Test]
        public void DirtyChunkTracker_MarksChunkDirtyWhenFireIgnites()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using var simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, 1, out int mapId);
            TileCoord coord = AtmosTestFixtures.InteriorCoord(mapId, 1);

            using var tracker = new AtmosDirtyChunkTracker();
            var buffer = new List<int>();
            tracker.Update(simulation);
            tracker.ConsumeDirtyChunks(buffer);

            AtmosTestFixtures.IgnitePlasmaFire(simulation, coord, plasmaMoles: 10f, oxygenMoles: 40f);
            simulation.Tick(AtmosConstants.TickInterval);

            tracker.Update(simulation);
            tracker.ConsumeDirtyChunks(buffer);

            Assert.Contains(0, buffer);
        }

        [Test]
        public void DirtyChunkTracker_ReportsSlowDrift_AddedUpSinceTheLastReport()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using var simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, 2, out int mapId);
            TileCoord coord = AtmosTestFixtures.InteriorCoord(mapId, 2);

            using var tracker = new AtmosDirtyChunkTracker();
            var buffer = new List<int>();
            tracker.Update(simulation);
            tracker.ConsumeDirtyChunks(buffer);

            // Each step is far below any threshold; together they are a real change in the room.
            bool reported = false;
            for (int step = 0; step < 200 && !reported; step++)
            {
                simulation.DebugAddMoles(coord, AtmosConstants.Nitrogen, 0.02f);
                tracker.Update(simulation);
                tracker.ConsumeDirtyChunks(buffer);
                reported = buffer.Count > 0;
            }

            Assert.IsTrue(reported, "a slow drift reaches clients eventually");
        }

        [Test]
        public void DirtyChunkTracker_MarksChunkDirtyWhenWindStops()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using var simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, 8, out int mapId);
            TileCoord source = AtmosTestFixtures.InteriorCoord(mapId, 4);
            simulation.DebugAddMoles(source, AtmosConstants.Nitrogen, 200f);

            using var tracker = new AtmosDirtyChunkTracker();
            var buffer = new List<int>();
            bool sawWind = false;
            for (int tick = 0; tick < 200; tick++)
            {
                simulation.Tick(AtmosConstants.TickInterval);
                tracker.Update(simulation);
                sawWind |= AtmosWind.Sample(simulation, new TileCoord(mapId, source.Grid.x + 1, source.Grid.y)).sqrMagnitude > 0.01f;
                tracker.ConsumeDirtyChunks(buffer);
            }

            Assert.IsTrue(sawWind, "the pulse raised a wind");
            Assert.That(AtmosWind.Sample(simulation, new TileCoord(mapId, source.Grid.x + 1, source.Grid.y)).magnitude, Is.LessThan(AtmosWind.MinSpeed));

            // Everything the wind dying changed has been reported by now.
            tracker.Update(simulation);
            tracker.ConsumeDirtyChunks(buffer);
            Assert.IsEmpty(buffer);
        }

        [Test]
        public void ChangedCells_AddUpWhileTheChunkWaits_AndClearWhenTaken()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using var simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, 4, out int mapId);
            var first = new TileCoord(mapId, 1, 1);
            var second = new TileCoord(mapId, 3, 2);

            using var tracker = new AtmosDirtyChunkTracker();
            var buffer = new List<int>();
            var cells = new ulong[AtmosChunkPatch.ChangedWords];
            tracker.Update(simulation);
            tracker.ConsumeDirtyChunks(buffer);
            tracker.TakeChangedCells(0, cells);

            // Two updates see two different cells move before the chunk goes out.
            simulation.SetTemperature(first, 850f);
            tracker.Update(simulation);
            simulation.SetTemperature(second, 850f);
            tracker.Update(simulation);
            Assert.IsTrue(tracker.TryTakeDirtyChunk(out int chunk));
            Assert.AreEqual(0, chunk);
            Assert.IsFalse(tracker.TryTakeDirtyChunk(out _), "queued once");

            tracker.TakeChangedCells(0, cells);
            Assert.IsTrue(AtmosChunkPatch.IsSet(cells, Local(first)), "the first move is kept while queued");
            Assert.IsTrue(AtmosChunkPatch.IsSet(cells, Local(second)));
            Assert.IsFalse(AtmosChunkPatch.IsSet(cells, Local(new TileCoord(mapId, 2, 3))), "a cell that didn't move");

            tracker.TakeChangedCells(0, cells);
            Assert.AreEqual(0, AtmosChunkPatch.Count(cells), "taking forgets them");
        }

        [Test]
        public void MarkedCells_QueueTheChunkOnTheNextUpdate()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using var simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, 2, out _);

            using var tracker = new AtmosDirtyChunkTracker();
            var buffer = new List<int>();
            var cells = new ulong[AtmosChunkPatch.ChangedWords];
            tracker.Update(simulation);
            tracker.ConsumeDirtyChunks(buffer);
            tracker.TakeChangedCells(0, cells);

            var marked = new ulong[AtmosChunkPatch.ChangedWords];
            AtmosChunkPatch.Set(marked, 17);
            tracker.MarkCellsChanged(0, marked);
            Assert.IsFalse(tracker.TryTakeDirtyChunk(out _), "not again in the same send");

            tracker.Update(simulation);
            Assert.IsTrue(tracker.TryTakeDirtyChunk(out int chunk));
            Assert.AreEqual(0, chunk);
            tracker.TakeChangedCells(0, cells);
            Assert.AreEqual(1, AtmosChunkPatch.Count(cells));
            Assert.IsTrue(AtmosChunkPatch.IsSet(cells, 17));
        }

        private static ushort Smoke(float moles) => (ushort)(AtmosCellVisualEncoding.EncodeSmoke(moles) << 8);

        private static int Local(TileCoord coord) => coord.Grid.y * AtmosConstants.ChunkSize + coord.Grid.x;

        [Test]
        public void DirtyChunkTracker_Cap_SendsOldestFirst_AndKeepsTheRest()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using var simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, 40, 8, out int mapId);

            using var tracker = new AtmosDirtyChunkTracker();
            var buffer = new List<int>();
            tracker.Update(simulation);
            tracker.ConsumeDirtyChunks(buffer, 1);
            Assert.That(buffer, Has.Count.EqualTo(1));
            int first = buffer[0];

            // The waiting chunk goes out next, and the sent one can queue again behind it.
            simulation.SetTemperature(new TileCoord(mapId, simulation.Chunks[first].ChunkKey.x * AtmosConstants.ChunkSize + 1, 1), 850f);
            tracker.Update(simulation);
            tracker.ConsumeDirtyChunks(buffer, 1);
            Assert.That(buffer, Has.Count.EqualTo(1));
            Assert.That(buffer[0], Is.Not.EqualTo(first));
            tracker.ConsumeDirtyChunks(buffer);
            Assert.That(buffer, Does.Contain(first));
        }
    }
}
