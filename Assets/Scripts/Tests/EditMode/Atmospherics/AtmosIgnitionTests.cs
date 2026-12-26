using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Electricity;
using SS3D.Systems.Liquids;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests.Atmospherics
{
    /// <summary>plasma-ignition.plan.md: /tg/'s hotspot_expose rule on the atmos simulation.</summary>
    public sealed class AtmosIgnitionTests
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

        [TestCase(0.6f, 0.6f, 1000f, true)]
        [TestCase(0.5f, 10f, 1000f, false)]
        [TestCase(10f, 0.5f, 1000f, false)]
        [TestCase(10f, 10f, 373f, false)]
        [TestCase(10f, 10f, 374f, true)]
        public void CanIgnite_FollowsTgThresholds(float oxygen, float plasma, float source, bool expected)
        {
            Assert.AreEqual(expected, AtmosIgnition.CanIgnite(oxygen, plasma, source));
        }

        [Test]
        public void Spark_InPlasmaAndAir_StartsAFireThatSpreads()
        {
            using AtmosSimulation simulation = PlasmaRoom(plasmaPerCell: 2f, out int mapId, out TileCoord center);
            float plasmaBefore = AtmosTestFixtures.SumGas(simulation, mapId, RoomSize, AtmosConstants.Plasma);
            float carbonDioxideBefore = AtmosTestFixtures.SumGas(simulation, mapId, RoomSize, AtmosConstants.CarbonDioxide);

            Assert.IsTrue(AtmosIgnition.TryExpose(AtmosTestFixtures.Ledgered(simulation), center, Sparks.Temperature));
            for (int tick = 0; tick < 50; tick++)
                simulation.Tick(AtmosConstants.TickInterval);

            float plasmaAfter = AtmosTestFixtures.SumGas(simulation, mapId, RoomSize, AtmosConstants.Plasma);
            float carbonDioxideAfter = AtmosTestFixtures.SumGas(simulation, mapId, RoomSize, AtmosConstants.CarbonDioxide);
            Assert.Less(plasmaAfter, plasmaBefore * 0.5f, "the burn ate the plasma");
            Assert.Greater(carbonDioxideAfter, carbonDioxideBefore + 1f, "and left carbon dioxide");

            TileCoord corner = new(mapId, AtmosTestFixtures.InteriorOrigin, AtmosTestFixtures.InteriorOrigin);
            Assert.IsTrue(simulation.TryGetCellTemperature(corner, out float cornerTemperature));
            Assert.Greater(cornerTemperature, AtmosFluxConstants.PlasmaIgnitionTemperature, "the fire reached the far corner");
        }

        [Test]
        public void Spark_WithTooLittlePlasma_DoesNothing()
        {
            using AtmosSimulation simulation = PlasmaRoom(plasmaPerCell: 0.4f, out _, out TileCoord center);
            simulation.TryGetCellTemperature(center, out float before);

            Assert.IsFalse(AtmosIgnition.TryExpose(AtmosTestFixtures.Ledgered(simulation), center, Sparks.Temperature));
            simulation.TryGetCellTemperature(center, out float after);
            Assert.AreEqual(before, after);
        }

        // Without a height it is a tile on fire: a lit cigarette broke the tank in the smoker's survival box (owner, 2026-12-26).
        [Test]
        public void Ember_LightsPlasma_ButReachesNothingOnItsTile()
        {
            using AtmosSimulation simulation = PlasmaRoom(plasmaPerCell: 2f, out _, out TileCoord center);
            float? height = HeightTold(() => AtmosIgnition.TryExposeEmber(AtmosTestFixtures.Ledgered(simulation), center));

            Assert.IsTrue(height.HasValue, "a tank takes heat only from what tells no height");
            foreach (float liquidHeight in new[] { -1f, 0f, 2f })
            {
                Assert.IsFalse(FloorLiquidHeat.FlameReaches(height.Value, liquidHeight));
            }
        }

        [Test]
        public void SmallFlame_LightsPlasma_AndCarriesItsHeight()
        {
            using AtmosSimulation simulation = PlasmaRoom(plasmaPerCell: 2f, out _, out TileCoord center);
            float? height = HeightTold(() => AtmosIgnition.TryExpose(AtmosTestFixtures.Ledgered(simulation), center,
                AtmosIgnition.OpenFlameTemperature, flameHeight: 0.9f));

            Assert.AreEqual(0.9f, height, "what is not engulfed tells by the height where the flame is");
        }

        [Test]
        public void ColdSource_DoesNothing()
        {
            using AtmosSimulation simulation = PlasmaRoom(plasmaPerCell: 2f, out _, out TileCoord center);

            Assert.IsFalse(AtmosIgnition.TryExpose(AtmosTestFixtures.Ledgered(simulation), center, 300f));
        }

        [Test]
        public void BurningCell_IsNotExposedAgain()
        {
            using AtmosSimulation simulation = PlasmaRoom(plasmaPerCell: 2f, out _, out TileCoord center);
            simulation.SetTemperature(center, 900f);

            Assert.IsFalse(AtmosIgnition.TryExpose(AtmosTestFixtures.Ledgered(simulation), center, Sparks.Temperature));
            simulation.TryGetCellTemperature(center, out float after);
            Assert.AreEqual(900f, after, "a cell already past ignition is left to burn as it is");
        }

        [Test]
        public void BrokenLightSparks_EveryThreeToNineMinutes_OnlyIfItWasLit()
        {
            Assert.AreEqual(180f, LightBulbRules.BrokenSparkDelay(0f));
            Assert.AreEqual(540f, LightBulbRules.BrokenSparkDelay(1f));
            Assert.AreEqual(540f, LightBulbRules.BrokenSparkDelay(2f));
            Assert.IsTrue(LightBulbRules.SparksOnBreak(wasLit: true));
            Assert.IsFalse(LightBulbRules.SparksOnBreak(wasLit: false));
        }

        [Test]
        public void WallMountedLight_SparksIntoTheTileItFaces()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Content/WorldObjects/Structures/WallMounts/Lights/LightBulbFixture.prefab");
            var tile = AssetDatabase.LoadAssetAtPath<TileObjectSo>(
                "Assets/Content/Data/TileMap/Resources/Structures/WallMounts/Lights/LightBulbFixture.asset");
            GameObject fixture = Object.Instantiate(prefab);
            _instantiated.Add(fixture);
            PlacedTileObject placed = fixture.GetComponentInChildren<PlacedTileObject>();
            SetField(placed, "_tileObjectSo", tile);
            SetField(placed, "_worldOrigin", new Vector2Int(4, 7));
            SetField(placed, "_dir", Direction.East);
            LightFixtureBulb bulb = fixture.GetComponentInChildren<LightFixtureBulb>();

            Vector3 heat = Sparks.AirPosition(bulb, new Vector3(4.3f, 2f, 7.1f));

            Assert.AreEqual(5, Mathf.RoundToInt(heat.x), "a light on the wall's tile sparks into the room it faces");
            Assert.AreEqual(7, Mathf.RoundToInt(heat.z));
        }

        [Test]
        public void FloorSpark_StaysWhereItIs()
        {
            var body = new GameObject("body");
            _instantiated.Add(body);
            Vector3 at = new(3.2f, 1f, 2.9f);

            Assert.AreEqual(at, Sparks.AirPosition(body.transform, at));
        }

        private static void SetField(object target, string name, object value)
        {
            System.Reflection.FieldInfo field = target.GetType().GetField(name,
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(field, name);
            field.SetValue(target, value);
        }

        // The height one exposure tells its listeners, once it has set the cell alight.
        private static float? HeightTold(System.Func<bool> expose)
        {
            var heights = new List<float?>();
            void Listen(AtmosSimulation _, TileCoord __, float ___, float? height) => heights.Add(height);
            AtmosIgnition.Exposed += Listen;
            try
            {
                Assert.IsTrue(expose());
            }
            finally
            {
                AtmosIgnition.Exposed -= Listen;
            }

            Assert.AreEqual(1, heights.Count);
            return heights[0];
        }

        private AtmosSimulation PlasmaRoom(float plasmaPerCell, out int mapId, out TileCoord center)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            AtmosSimulation simulation = AtmosTestFixtures.CreateSealedRoomSimulation(context, RoomSize, out mapId);
            for (int x = 0; x < RoomSize; x++)
            {
                for (int z = 0; z < RoomSize; z++)
                {
                    simulation.DebugAddMoles(new TileCoord(mapId, AtmosTestFixtures.InteriorOrigin + x,
                        AtmosTestFixtures.InteriorOrigin + z), AtmosConstants.Plasma, plasmaPerCell);
                }
            }

            center = AtmosTestFixtures.InteriorCoord(mapId, RoomSize);
            return simulation;
        }
    }
}
