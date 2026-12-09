using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Electricity;
using SS3D.Systems.Tile;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests.Atmospherics
{
    /// <summary>Fire scorch (owner, 2026-12-09): char builds with flame and lingering heat, and only grows.</summary>
    public sealed class AtmosScorchTests
    {
        private const int RoomSize = 5;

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
        public void CharRate_FlameAndHeat()
        {
            Assert.AreEqual(0f, AtmosScorch.CharRate(0f, 293f), "room air doesn't char");
            Assert.AreEqual(0f, AtmosScorch.CharRate(0f, AtmosScorch.HeatCharStartKelvin), "nor air just at the start");
            Assert.AreEqual(1f / AtmosScorch.SecondsToCharInFire, AtmosScorch.CharRate(1f, 293f), 1e-5f, "full flame");
            Assert.AreEqual(1f / AtmosScorch.SecondsToCharInHeat, AtmosScorch.CharRate(0f, 5000f), 1e-5f,
                "heat alone is capped at its full rate");
        }

        [TestCase(0, 0)]
        [TestCase(123, -45)]
        [TestCase(-300, 300)]
        [TestCase(-1, -1)]
        public void PackedCoords_RoundTrip(int x, int z)
        {
            Assert.AreEqual(new Vector2Int(x, z), AtmosScorch.Unpack(AtmosScorch.Pack(x, z)));
        }

        [Test]
        public void PlasmaFire_CharsTheRoom_AndCharNeverFades()
        {
            using AtmosSimulation simulation = PlasmaRoom(out int mapId, out TileCoord center);
            var scorch = new AtmosScorch();

            Assert.IsTrue(AtmosIgnition.TryExpose(simulation, center, Sparks.Temperature));
            for (int tick = 0; tick < 100; tick++)
            {
                simulation.Tick(AtmosConstants.TickInterval);
                scorch.Accumulate(simulation, AtmosConstants.TickInterval);
            }

            TileCoord corner = new(mapId, AtmosTestFixtures.InteriorOrigin, AtmosTestFixtures.InteriorOrigin);
            Assert.Greater(scorch.LevelAt(center), 0.5f, "the fire's heart is charred");
            Assert.Greater(scorch.LevelAt(corner), 0.2f, "and the fire spread its soot to the corner");
            Assert.IsTrue(scorch.Dirty);

            scorch.TakeSnapshot(out int[] coords, out byte[] levels);
            Assert.AreEqual(scorch.Count, coords.Length);
            Assert.AreEqual(coords.Length, levels.Length);
            Assert.IsFalse(scorch.Dirty, "a snapshot is the news");

            float charred = scorch.LevelAt(center);
            for (int x = 0; x < RoomSize; x++)
            {
                for (int z = 0; z < RoomSize; z++)
                    simulation.DebugSetTemperature(new TileCoord(mapId, AtmosTestFixtures.InteriorOrigin + x,
                        AtmosTestFixtures.InteriorOrigin + z), 293f);
            }

            for (int tick = 0; tick < 20; tick++)
            {
                simulation.Tick(AtmosConstants.TickInterval);
                scorch.Accumulate(simulation, AtmosConstants.TickInterval);
            }

            Assert.GreaterOrEqual(scorch.LevelAt(center), charred, "cooled air leaves the char where it was");
        }

        [Test]
        public void UnlitPlasma_DoesNotChar()
        {
            using AtmosSimulation simulation = PlasmaRoom(out _, out TileCoord center);
            var scorch = new AtmosScorch();

            for (int tick = 0; tick < 50; tick++)
            {
                simulation.Tick(AtmosConstants.TickInterval);
                scorch.Accumulate(simulation, AtmosConstants.TickInterval);
            }

            Assert.AreEqual(0, scorch.Count);
            Assert.AreEqual(0f, scorch.LevelAt(center));
            Assert.IsFalse(scorch.Dirty);
        }

        private AtmosSimulation PlasmaRoom(out int mapId, out TileCoord center)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            AtmosSimulation simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, RoomSize, out mapId);
            for (int x = 0; x < RoomSize; x++)
            {
                for (int z = 0; z < RoomSize; z++)
                {
                    simulation.DebugAddMoles(new TileCoord(mapId, AtmosTestFixtures.InteriorOrigin + x,
                        AtmosTestFixtures.InteriorOrigin + z), AtmosConstants.Plasma, 2f);
                }
            }

            center = AtmosTestFixtures.InteriorCoord(mapId, RoomSize);
            return simulation;
        }
    }
}
