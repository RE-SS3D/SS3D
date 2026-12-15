using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Electricity;
using SS3D.Systems.Firefighting;
using SS3D.Systems.Tile;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests.Atmospherics
{
    /// <summary>design/atmospherics.md §5: where an extinguisher's spray lands, and that it puts a plasma fire out.</summary>
    public sealed class ExtinguisherSprayTests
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

        [TestCase(0f, 1f, true)]
        [TestCase(0f, 3f, true)]
        [TestCase(0f, 4f, false)]
        [TestCase(0f, -1f, false)]
        [TestCase(1f, 3f, true)]
        [TestCase(2f, 3f, false)]
        [TestCase(1f, 1f, false)]
        public void Reaches_ThreeTilesAhead_ThreeWideAtTheEnd(float x, float z, bool expected)
        {
            Assert.AreEqual(expected, ExtinguisherSpray.Reaches(Vector3.up, Vector3.forward, new Vector3(x, 0f, z)));
        }

        [Test]
        public void Reaches_WithoutADirection_Nothing() =>
            Assert.IsFalse(ExtinguisherSpray.Reaches(Vector3.zero, Vector3.up, Vector3.zero));

        [Test]
        public void CollectTiles_TakesTheWedge()
        {
            var tiles = new List<Vector2Int>();
            ExtinguisherSpray.CollectTiles(new Vector3(10f, 1f, 10f), Vector3.right, tiles);

            CollectionAssert.Contains(tiles, new Vector2Int(13, 10));
            CollectionAssert.Contains(tiles, new Vector2Int(13, 11));
            CollectionAssert.DoesNotContain(tiles, new Vector2Int(9, 10));
            CollectionAssert.DoesNotContain(tiles, new Vector2Int(14, 10));
        }

        [TestCase(200f, 200f)]
        [TestCase(293.15f, 293.15f)]
        [TestCase(500f, 293.15f)]
        [TestCase(2000f, 500f)]
        public void Cooled_QuartersHeat_NeverBelowRoomTemperature(float before, float after) =>
            Assert.AreEqual(after, ExtinguisherSpray.Cooled(before), 0.01f);

        [Test]
        public void SprayingABurningRoom_PutsItOut_AndLeavesTheFuel()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using AtmosSimulation simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, RoomSize, out int mapId);
            var room = new List<TileCoord>();
            for (int x = 0; x < RoomSize; x++)
            {
                for (int z = 0; z < RoomSize; z++)
                {
                    var coord = new TileCoord(mapId, AtmosTestFixtures.InteriorOrigin + x, AtmosTestFixtures.InteriorOrigin + z);
                    simulation.DebugAddMoles(coord, AtmosConstants.Plasma, 2f);
                    room.Add(coord);
                }
            }

            AtmosLedgerSite cells = AtmosTestFixtures.Ledgered(simulation);
            Assert.IsTrue(AtmosIgnition.TryExpose(cells, AtmosTestFixtures.InteriorCoord(mapId, RoomSize), Sparks.Temperature));
            for (int tick = 0; tick < 10; tick++)
                simulation.Tick(AtmosConstants.TickInterval);

            // Two more sprays follow the first, a cooldown apart.
            int between = Mathf.CeilToInt(ExtinguisherSpray.CooldownSeconds / AtmosConstants.TickInterval);
            for (int spray = 0; spray < 3; spray++)
            {
                room.ForEach(coord => ExtinguisherSpray.Cool(cells, coord));
                for (int tick = 0; tick < between; tick++)
                    simulation.Tick(AtmosConstants.TickInterval);
            }

            float hottest = 0f;
            foreach (TileCoord coord in room)
            {
                simulation.TryGetCellTemperature(coord, out float temperature);
                hottest = Mathf.Max(hottest, temperature);
            }

            Assert.Less(hottest, AtmosFluxConstants.PlasmaIgnitionTemperature, "three sprays put the room out");
            Assert.Greater(AtmosTestFixtures.SumGas(simulation, mapId, RoomSize, AtmosConstants.Plasma), 1f, "the plasma stays, ready to light again");
        }
    }
}
