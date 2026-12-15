using NUnit.Framework;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// The heat of the floor's liquid (<see cref="FloorLiquidTileHeat"/>, 2026-12_matter-model.md Decisions 53–56): a tile
    /// follows its air, a litre in about a second and a deep pool slower, keeps its heat over vacuum, and its joules ride its
    /// litres, so spreading, wind and mixing neither make nor lose heat and a pour brings its own temperature.
    /// </summary>
    public sealed class FloorLiquidTileHeatTests
    {
        private const float Film = 1.2f;
        private const float Flow = 0.12f;
        private const byte Water = 1;
        private const byte Oil = 2;

        // Oil holds less heat a litre than water, so mixing them by litres alone would be wrong.
        private const float OilHeatPerLitre = 1800f;

        private static readonly FloorLiquidTraits[] Kinds = { new(), new(0.5f, 1.3f, FloorLiquidDrying.Stays, 120f, FloorLiquidSlip.Water), new(0.8f, 0.6f) };
        private static readonly FloorLiquidPoints[] Points = { FloorLiquidPoints.Water, FloorLiquidPoints.Water, new(250f, 620f, 480f) };
        private static readonly float[] HeatPerLitre = { 0f, FloorLiquidTileHeat.WaterHeatPerLitre, OilHeatPerLitre };

        private FakeFloorTerrain _terrain;
        private FakeFloorLiquidGrid _grid;
        private FloorLiquidTiles _tiles;
        private Air _air;
        private FloorLiquidHeat _heat;

        [SetUp]
        public void SetUp()
        {
            _terrain = new FakeFloorTerrain();
            _grid = new FakeFloorLiquidGrid(_terrain);
            _tiles = new FloorLiquidTiles(_terrain, _grid, Kinds, Film, Flow, heatPerLitre: HeatPerLitre);
            _air = new Air();
            _heat = new FloorLiquidHeat(_tiles, Kinds, Points, _air);
        }

        [TearDown]
        public void TearDown()
        {
            _tiles.Dispose();
        }

        // Decision 54: a litre closes 90 % of its gap to the air in about a second; twenty litres take about twenty.
        [TestCase(1f, 1f)]
        [TestCase(20f, 20f)]
        public void ATile_FollowsItsAir_TheSlowerTheDeeper(float litres, float seconds)
        {
            _terrain.Floor(0, 0, 0, 0);
            _terrain.WallRing(-1, -1, 1, 1);
            Pour(0, 0, litres, Water, 350f);
            _air.Temperature = 290f;
            _heat.Feel(seconds);

            Assert.That(_tiles.KelvinAt(Tile(0, 0)), Is.EqualTo(296f).Within(0.5f), "90 % of the 60 K gap closed");
            _heat.Feel(seconds * 3f);
            Assert.That(_tiles.KelvinAt(Tile(0, 0)), Is.EqualTo(290f).Within(0.1f), "and never past the air");
        }

        [Test]
        public void ATile_OverVacuum_KeepsItsHeat()
        {
            _terrain.Floor(0, 0, 0, 0);
            _terrain.WallRing(-1, -1, 1, 1);
            Pour(0, 0, 1f, Water, 300f);
            _air.Temperature = 3f;
            _air.Pressure = 0f;
            _heat.Feel(10f);

            Assert.That(_tiles.KelvinAt(Tile(0, 0)), Is.EqualTo(300f).Within(1e-3f));
            Assert.That(_heat.FrozenShare(Tile(0, 0)), Is.EqualTo(0f), "nothing cold touches it");
        }

        // Decision 56: heat rides the litres, and temperature is heat over the kinds' heat capacity.
        [Test]
        public void APour_BringsItsTemperature_AndMixesByHeatCapacity()
        {
            _terrain.Floor(0, 0, 0, 0);
            _terrain.WallRing(-1, -1, 1, 1);
            Pour(0, 0, 1f, Water, 280f);
            Pour(0, 0, 1f, Water, 340f);
            Assert.That(_tiles.KelvinAt(Tile(0, 0)), Is.EqualTo(310f).Within(1e-2f), "water on water: halfway");

            Pour(0, 0, 2f, Oil, 400f);
            float water = 2f * FloorLiquidTileHeat.WaterHeatPerLitre;
            float oil = 2f * OilHeatPerLitre;
            Assert.That(_tiles.KelvinAt(Tile(0, 0)), Is.EqualTo((310f * water + 400f * oil) / (water + oil)).Within(1e-2f), "oil holds less");
        }

        [Test]
        public void APourWithNoTemperature_ComesAtItsAirs()
        {
            _terrain.Floor(0, 0, 0, 0);
            _grid.Air = (260f, 500f);
            _tiles.Pour(Tile(0, 0), Vector2.zero, 0f, new FloorLiquidMix(Water, 1f));

            Assert.That(_tiles.KelvinAt(Tile(0, 0)), Is.EqualTo(260f).Within(1e-3f));
        }

        // A deep room, so no tile thins to nothing in the wind and every litre stays: then every joule must too.
        [Test]
        public void Spreading_WindAndMixing_KeepEveryJoule()
        {
            _terrain.Floor(0, 0, 2, 2);
            _terrain.WallRing(-1, -1, 3, 3);
            _terrain.Wind = new Vector2(1.5f, 0.5f);
            Pour(0, 0, 20f, Water, 280f);
            Pour(2, 2, 15f, Oil, 360f);
            Pour(1, 1, 10f, Water, 330f);
            float heat = _tiles.TotalHeat;

            for (int step = 0; step < 300; step++)
            {
                _tiles.Step();
            }

            Assert.That(_tiles.TotalLitres, Is.EqualTo(45f).Within(0.01f).Percent, "a sealed floor keeps its litres");
            Assert.That(_tiles.TotalHeat, Is.EqualTo(heat).Within(0.01f).Percent, "and its heat");
            float coldest = Mathf.Min(_tiles.KelvinAt(Tile(0, 0)), _tiles.KelvinAt(Tile(2, 2)));
            float hottest = Mathf.Max(_tiles.KelvinAt(Tile(0, 0)), _tiles.KelvinAt(Tile(2, 2)));
            Assert.That(hottest - coldest, Is.LessThan(5f), "it mixed");
        }

        [Test]
        public void Drying_TakesItsHeat_AndLeavesTheTemperature()
        {
            _terrain.Floor(0, 0, 0, 0);
            _terrain.WallRing(-1, -1, 1, 1);
            Pour(0, 0, 0.5f, Oil, 330f);
            Pour(0, 0, 0.5f, Water, 330f);
            _tiles.Age(30f);

            Assert.That(_tiles.KelvinAt(Tile(0, 0)), Is.EqualTo(330f).Within(1e-2f));
        }

        // A mix holds four kinds: a fifth runs in under the main kind's name, and a trace folds into it. Either way the litres
        // change what they are, not how hot they are (found with the perf run's 9 kinds, 2026-12-15: lube with a little
        // welding fuel cooled 50 K in warm air and froze).
        [Test]
        public void KindsPastTheSlots_KeepTheTemperature_PouredOrRunIn()
        {
            FloorLiquidTraits[] kinds = { new(), new(), new(), new(), new(), new(), new() };
            float[] heatPerLitre = { 0f, 4000f, 1800f, 1900f, 4100f, 100000f, 2500f };
            var terrain = new FakeFloorTerrain();
            terrain.Floor(0, 0, 3, 0);
            terrain.WallRing(-1, -1, 4, 1);
            var tiles = new FloorLiquidTiles(terrain, new FakeFloorLiquidGrid(terrain), kinds, Film, Flow, heatPerLitre: heatPerLitre);
            try
            {
                for (byte kind = 1; kind <= 4; kind++)
                {
                    Assert.That(tiles.Pour(Tile(0, 0), Vector2.zero, 0f, new FloorLiquidMix(kind, kind == 1 ? 20f : 2f), 300f), Is.True);
                }

                Assert.That(tiles.Pour(Tile(0, 0), Vector2.zero, 0f, new FloorLiquidMix(5, 0.5f), 300f), Is.True);
                Assert.That(tiles.KelvinAt(Tile(0, 0)), Is.EqualTo(300f).Within(0.01f), "a fifth kind poured on");

                Assert.That(tiles.Pour(Tile(3, 0), Vector2.zero, 0f, new FloorLiquidMix(6, 20f), 300f), Is.True);
                Assert.That(tiles.Pour(Tile(3, 0), Vector2.zero, 0f, new FloorLiquidMix(5, 3f), 300f), Is.True);
                for (int step = 0; step < 200; step++)
                {
                    tiles.Step();
                    for (int x = 0; x <= 3; x++)
                    {
                        if (tiles.LitresAt(Tile(x, 0)) > 0f)
                        {
                            Assert.That(tiles.KelvinAt(Tile(x, 0)), Is.EqualTo(300f).Within(0.01f), $"tile {x} after step {step}");
                        }
                    }
                }
            }
            finally
            {
                tiles.Dispose();
            }
        }

        private static TileCoord Tile(int x, int y) => new(0, x, y);

        private void Pour(int x, int y, float litres, byte kind, float kelvin) =>
            Assert.That(_tiles.Pour(Tile(x, y), Vector2.zero, 0f, new FloorLiquidMix(kind, litres), kelvin), Is.True);

        private sealed class Air : IFloorLiquidAir
        {
            public float Temperature = 293.15f;
            public float Pressure = 101.3f;

            public float TemperatureAt(TileCoord tile) => Temperature;

            public float OxygenAt(TileCoord tile) => 20f;

            public float PressureAt(TileCoord tile) => Pressure;

            public Vector2 WindAt(TileCoord tile) => Vector2.zero;

            public void Burnt(TileCoord tile, float litres)
            {
            }
        }
    }
}
