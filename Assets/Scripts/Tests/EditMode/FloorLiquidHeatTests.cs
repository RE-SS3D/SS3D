using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Gravity;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Heat and the floor's liquid on a hand-made station with made-up air (<see cref="FloorLiquidHeat"/>): water freezes in the
    /// cold and stays put, thaws and runs on, and boils away; fuel catches from a flame at its flash point and not below, burns
    /// away at its surface, sets the fuel beside it alight after half a second, burns low where air is short, and goes out under
    /// more water than fuel, or some seconds after the air has. A drain
    /// pulls the liquid round it in, and nothing with gravity off.
    /// </summary>
    public sealed class FloorLiquidHeatTests
    {
        private const float Film = 1.2f;
        private const float Flow = 0.12f;
        private const float Step = FloorLiquidTiles.StepSeconds;
        private const byte Water = 1;
        private const byte Fuel = 2;
        private const byte Oil = 3;

        private static readonly FloorLiquidTraits[] Kinds =
        {
            new(),
            new(0.5f, 1.3f, FloorLiquidDrying.Stays, 120f, FloorLiquidSlip.Water),
            new(0.5f, 1.3f),
            new(0.8f, 0.6f),
        };

        private static readonly FloorLiquidPoints[] Points =
        {
            FloorLiquidPoints.Water,
            FloorLiquidPoints.Water,
            new(230f, 520f, 330f),
            new(250f, 620f, 480f),
        };

        private Terrain _terrain;
        private Air _air;
        private FloorLiquidTiles _tiles;
        private FloorLiquidHeat _heat;

        [SetUp]
        public void SetUp()
        {
            _terrain = new Terrain();
            _air = new Air();
            _tiles = new FloorLiquidTiles(_terrain, new FakeFloorLiquidGrid(_terrain.Floors, null), Kinds, Film, Flow);
            _heat = new FloorLiquidHeat(_tiles, Kinds, Points, _air);
        }

        [TearDown]
        public void TearDown()
        {
            FloorDrain.ServerRemove(Tile(2, 0));
            _tiles.Dispose();
        }

        [Test]
        public void Water_InAirBelowFreezing_Freezes_AndStaysWhereItLies()
        {
            _terrain.Floor(0, 0, 4, 0);
            Pour(Tile(0, 0), 3f, Water);
            _air.Temperature = 250f;

            // Three litres poured at room temperature take about three seconds to cool to the air first (Decision 54).
            Feel(13);

            Assert.That(_heat.FrozenShare(Tile(0, 0)), Is.EqualTo(1f).Within(1e-4f), "it froze");
            Steps(50);
            Assert.That(_tiles.LitresAt(Tile(0, 0)), Is.EqualTo(3f).Within(1e-4f), "ice doesn't run");
            Assert.That(_tiles.LitresAt(Tile(1, 0)), Is.EqualTo(0f));
        }

        [Test]
        public void Ice_InWarmAir_Thaws_AndRunsOn()
        {
            _terrain.Floor(0, 0, 4, 0);
            Pour(Tile(0, 0), 3f, Water);
            _air.Temperature = 250f;
            Feel(10);
            _air.Temperature = 293.15f;
            Feel(20);

            Assert.That(_heat.FrozenShare(Tile(0, 0)), Is.EqualTo(0f), "it thawed");
            Steps(50);
            Assert.That(_tiles.LitresAt(Tile(1, 0)), Is.GreaterThan(0.1f), "and ran on");
        }

        [Test]
        public void Freezing_IsGradual_AndFasterInColderAir()
        {
            _terrain.Floor(0, 0, 0, 0);
            _terrain.Floor(4, 0, 4, 0);
            Pour(Tile(0, 0), 1f, Water);
            Pour(Tile(4, 0), 1f, Water);
            _air.Temperatures[new Vector2Int(4, 0)] = 173f;
            _air.Temperature = 263.15f;
            _heat.Feel(1f);

            float mild = _heat.FrozenShare(Tile(0, 0));
            Assert.That(mild, Is.GreaterThan(0f).And.LessThan(0.5f), "ten below freezes over some seconds");
            Assert.That(_heat.FrozenShare(Tile(4, 0)), Is.GreaterThan(mild * 3f), "space cold freezes far faster");
        }

        [Test]
        public void AWind_KeepsLiquidFromFreezing_AndCalmAirLetsItFreeze()
        {
            _terrain.Floor(0, 0, 4, 0);
            Pour(Tile(0, 0), 2f, Water);
            _air.Temperature = 3f;
            _air.Wind = new Vector2(4f, 0f);
            Feel(10);
            Assert.That(_heat.FrozenShare(Tile(0, 0)), Is.EqualTo(0f), "a gale keeps it running");

            _air.Wind = new Vector2(1.2f, 0f);
            _heat.Feel(1f);
            float breezy = _heat.FrozenShare(Tile(0, 0));
            Assert.That(breezy, Is.GreaterThan(0f), "a breeze lets it freeze");

            _air.Wind = Vector2.zero;
            _heat.Feel(1f);
            Assert.That(_heat.FrozenShare(Tile(0, 0)) - breezy, Is.GreaterThan(breezy * 1.2f), "still air freezes it faster");
        }

        [Test]
        public void ThinAir_FreezesLiquidSlowly_AndAVacuumNotAtAll()
        {
            _terrain.Floor(0, 0, 0, 0);
            _terrain.Floor(4, 0, 4, 0);
            Pour(Tile(0, 0), 1f, Water);
            _air.Temperature = 200f;
            _air.Pressure = 0f;
            Feel(10);
            Assert.That(_heat.FrozenShare(Tile(0, 0)), Is.EqualTo(0f), "a vacuum carries no cold");

            _air.Pressure = 10f;
            _heat.Feel(1f);
            float thin = _heat.FrozenShare(Tile(0, 0));
            Pour(Tile(4, 0), 1f, Water);
            _air.Pressure = 101.325f;
            _heat.Feel(1f);
            Assert.That(thin, Is.GreaterThan(0f));
            Assert.That(_heat.FrozenShare(Tile(4, 0)), Is.GreaterThan(thin * 3f), "station air freezes it far faster");
        }

        [Test]
        public void Water_InAirPastItsBoilingPoint_BoilsAway_AsFastAsTheAirHeatsIt()
        {
            _terrain.Floor(0, 0, 0, 0);
            Pour(Tile(0, 0), 2f, Water);
            _air.Temperature = 400f;
            Feel(15);

            // Boiling takes its latent heat (2026-12_matter-model.md Decision 69): held at 373 K, it boils off only as fast as
            // the air's heat reaches it, not at the old 7 s.
            Assert.That(_tiles.LitresAt(Tile(0, 0)), Is.GreaterThan(0f).And.LessThan(2f), "boiling");
            Assert.That(_tiles.KelvinAt(Tile(0, 0)), Is.EqualTo(373.15f).Within(0.5f), "at its boiling point");
            Feel(60);
            Assert.That(_tiles.LitresAt(Tile(0, 0)), Is.LessThan(0.1f), "nearly boiled away: the last of it boils slower, as less of it takes the air's heat");
        }

        [Test]
        public void Fuel_CatchesFromAFlameAtItsFlashPoint_AndNotBelow()
        {
            _terrain.Floor(0, 0, 1, 0);
            Pour(Tile(0, 0), 1f, Oil);
            Pour(Tile(1, 0), 1f, Fuel);

            Assert.That(_heat.Expose(Tile(0, 0), 400f), Is.False, "oil needs 480 K");
            Assert.That(_heat.Expose(Tile(1, 0), 400f), Is.True, "welding fuel catches at 330 K");
            Assert.That(_heat.Expose(Tile(0, 0), 500f), Is.True);
        }

        [TestCase(0.05f, 0f, true, TestName = "lying on the floor")]
        [TestCase(0.85f, 0f, false, TestName = "held over a puddle")]
        [TestCase(0.85f, 0.6f, true, TestName = "held over deep liquid")]
        public void ASmallFlame_ReachesAPool_OnlyWhereItIsDownAtTheSurface(float flame, float surface, bool reaches)
        {
            Assert.That(FloorLiquidHeat.FlameReaches(flame, surface), Is.EqualTo(reaches));
        }

        [Test]
        public void AFire_SetsTheFuelBesideItAlight_AfterHalfASecond()
        {
            _terrain.Floor(0, 0, 4, 0);
            for (int x = 0; x <= 2; x++)
            {
                Pour(Tile(x, 0), 1f, Fuel);
            }

            _heat.Expose(Tile(0, 0), FloorLiquidHeat.FlameKelvin);
            Burn(2);
            Assert.That(_heat.IsBurning(Tile(1, 0)), Is.False, "not yet");
            Burn(2);
            Assert.That(_heat.IsBurning(Tile(1, 0)), Is.True, "after half a second");
            Burn(4);
            Assert.That(_heat.IsBurning(Tile(2, 0)), Is.True, "and on along the fuel");
            Assert.That(_heat.IsBurning(Tile(3, 0)), Is.False, "never onto a dry floor");
        }

        [Test]
        public void AFire_BurnsItsFuelAway_AndGoesOut()
        {
            _terrain.Floor(0, 0, 0, 0);
            Pour(Tile(0, 0), 0.5f, Fuel);
            _heat.Expose(Tile(0, 0), FloorLiquidHeat.FlameKelvin);
            Burn(5);
            Assert.That(_tiles.LitresAt(Tile(0, 0)), Is.LessThan(0.5f), "it burns");
            Burn(300);

            Assert.That(_heat.IsBurning(Tile(0, 0)), Is.False, "out");
            Assert.That(_tiles.LitresAt(Tile(0, 0)), Is.EqualTo(0f), "and the fuel is gone");
        }

        [Test]
        public void MoreWaterThanFuel_PutsItOut()
        {
            _terrain.Floor(0, 0, 0, 0);
            Pour(Tile(0, 0), 1f, Fuel);
            _heat.Expose(Tile(0, 0), FloorLiquidHeat.FlameKelvin);
            Burn(1);
            Pour(Tile(0, 0), 2f, Water);
            Burn(1);

            Assert.That(_heat.IsBurning(Tile(0, 0)), Is.False);
        }

        [Test]
        public void ADeepPool_BurnsNoFasterThanAShallowOne()
        {
            _terrain.Floor(0, 0, 0, 0);
            _terrain.Floor(4, 0, 4, 0);
            Pour(Tile(0, 0), FuelFire.SurfaceLitres, Fuel);
            Pour(Tile(4, 0), 20f, Fuel);
            _heat.Expose(Tile(0, 0), FloorLiquidHeat.FlameKelvin);
            _heat.Expose(Tile(4, 0), FloorLiquidHeat.FlameKelvin);
            Burn(1);

            float shallow = FuelFire.SurfaceLitres - _tiles.LitresAt(Tile(0, 0));
            Assert.That(shallow, Is.GreaterThan(0f));
            Assert.That(20f - _tiles.LitresAt(Tile(4, 0)), Is.EqualTo(shallow).Within(1e-3f), "only its surface burns");
        }

        [Test]
        public void AFire_ShortOfAir_BurnsLow_AndFlaresUpWhenItReturns()
        {
            _terrain.Floor(0, 0, 0, 0);
            Pour(Tile(0, 0), 5f, Fuel);
            _heat.Expose(Tile(0, 0), FloorLiquidHeat.FlameKelvin);
            Burn(1);
            Assert.That(_heat.FireAt(Tile(0, 0)), Is.EqualTo(255), "a pool burns at its strongest until little is left");

            _air.Oxygen = 1f;
            Burn(1);
            Assert.That(_heat.FireAt(Tile(0, 0)), Is.GreaterThan(0).And.LessThan(100), "low");
            _air.Oxygen = 0f;
            BurnFor(5f);
            Assert.That(_heat.IsBurning(Tile(0, 0)), Is.True, "it smoulders a while with none");
            _air.Oxygen = 20f;
            Burn(1);
            Assert.That(_heat.FireAt(Tile(0, 0)), Is.EqualTo(255), "and flares up");
        }

        [Test]
        public void InAVacuum_AFireGoesOutAtOnce()
        {
            _terrain.Floor(0, 0, 0, 0);
            Pour(Tile(0, 0), 1f, Fuel);
            _heat.Expose(Tile(0, 0), FloorLiquidHeat.FlameKelvin);
            _air.Oxygen = 0f;
            _air.Pressure = 0f;
            Burn(1);
            Assert.That(_heat.IsBurning(Tile(0, 0)), Is.False);
        }

        [Test]
        public void WithNoOxygen_NothingCatches_AndAFireGoesOutInSomeSeconds()
        {
            _terrain.Floor(0, 0, 1, 0);
            Pour(Tile(0, 0), 1f, Fuel);
            Pour(Tile(1, 0), 1f, Fuel);
            _heat.Expose(Tile(1, 0), FloorLiquidHeat.FlameKelvin);
            _air.Oxygen = 0f;

            Assert.That(_heat.Expose(Tile(0, 0), FloorLiquidHeat.FlameKelvin), Is.False);
            BurnFor(11f);
            Assert.That(_heat.IsBurning(Tile(1, 0)), Is.False);
        }

        [Test]
        public void FrostAndFire_GoOutWithTheTile()
        {
            _terrain.Floor(0, 0, 1, 0);
            Pour(Tile(0, 0), 2f, Water);
            Pour(Tile(1, 0), 1f, Fuel);
            _air.Temperatures[new Vector2Int(0, 0)] = 200f;
            Feel(10);
            _heat.Expose(Tile(1, 0), FloorLiquidHeat.FlameKelvin);
            Burn(1);
            List<FloorLiquidTileSnapshot> sent = new();
            _tiles.TakeChanges(sent);

            Assert.That(sent.Find(s => s.Tile == Tile(0, 0)).Frozen, Is.EqualTo(255));
            Assert.That(sent.Find(s => s.Tile == Tile(1, 0)).Burning, Is.GreaterThan(0));
            Assert.That(sent.Find(s => s.Tile == Tile(0, 0)).Burning, Is.EqualTo(0));
        }

        [Test]
        public void FrozenLiquid_SlipsAsIce_WhateverFroze()
        {
            FloorLiquidMix water = new(Water, 1f);
            FloorLiquidMix fuel = new(Fuel, 1f);

            Assert.That(WetFloor.SlipOf(Kinds, water, 0f), Is.EqualTo(FloorLiquidSlip.Water));
            Assert.That(WetFloor.SlipOf(Kinds, water, 0f, 1f), Is.EqualTo(FloorLiquidSlip.Ice));
            Assert.That(WetFloor.SlipOf(Kinds, fuel, 0f, 0.6f), Is.EqualTo(FloorLiquidSlip.Ice));
        }

        [Test]
        public void ADrain_PullsTheLiquidRoundItIn_AndTakesItAway()
        {
            _terrain.Floor(0, 0, 4, 0);
            FloorDrain.ServerAdd(Tile(2, 0));
            Pour(Tile(0, 0), 2f, Water);
            Pour(Tile(4, 0), 2f, Water);

            Assert.That(FloorDrain.PullAt(Tile(1, 0), _terrain).x, Is.GreaterThan(0.4f), "toward it, harder than the wind liquid feels");
            Assert.That(FloorDrain.PullAt(Tile(2, 0), _terrain), Is.EqualTo(Vector2.zero), "not on its own tile");
            for (int i = 0; i < 400; i++)
            {
                _tiles.Step();
                _tiles.Scoop(Tile(2, 0), FloorDrain.LitresPerSecond * Step);
            }

            Assert.That(_tiles.TotalLitres, Is.LessThan(0.05f), "drained, film and all");
        }

        [Test]
        public void ADrain_DrainsNothing_WhileTheStationHasNoGravity()
        {
            _terrain.Floor(0, 0, 4, 0);
            FloorDrain.ServerAdd(Tile(2, 0));
            GravitySubSystem gravity = new GameObject("Gravity").AddComponent<GravitySubSystem>();
            SubSystems.Register(gravity);
            try
            {
                Assert.That(FloorDrain.ServerTiles, Has.Count.EqualTo(1));

                PrivateFields.Set(gravity, "_stationGravity", false);
                Assert.That(FloorDrain.ServerTiles, Is.Empty);
                Assert.That(FloorDrain.PullAt(Tile(1, 0), _terrain), Is.EqualTo(Vector2.zero), "it pulls nothing either");

                PrivateFields.Set(gravity, "_stationGravity", true);
                Assert.That(FloorDrain.ServerTiles, Has.Count.EqualTo(1), "it drains again");
            }
            finally
            {
                SubSystems.Unregister(gravity);
                Object.DestroyImmediate(gravity.gameObject);
            }
        }

        private static TileCoord Tile(int x, int y) => new(0, x, y);

        private void Pour(TileCoord tile, float litres, byte kind) => _tiles.Pour(tile, Vector2.zero, 0f, new FloorLiquidMix(kind, litres));

        private void Feel(int seconds)
        {
            for (int i = 0; i < seconds; i++)
            {
                _heat.Feel(1f);
            }
        }

        private void Burn(int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                _heat.Burn(Step);
            }
        }

        private void BurnFor(float seconds) => Burn(Mathf.CeilToInt(seconds / Step));

        private void Steps(int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                _tiles.Step();
            }
        }

        private sealed class Air : IFloorLiquidAir
        {
            public readonly Dictionary<Vector2Int, float> Temperatures = new();
            public float Temperature = 293.15f;
            public float Oxygen = 20f;
            public float Pressure = 101.325f;
            public Vector2 Wind;

            public float TemperatureAt(TileCoord tile) => Temperatures.TryGetValue(tile.Grid, out float kelvin) ? kelvin : Temperature;

            public float OxygenAt(TileCoord tile) => Oxygen;

            public float PressureAt(TileCoord tile) => Pressure;

            public Vector2 WindAt(TileCoord tile) => Wind;
        }

        private sealed class Terrain : IFloorLiquidTerrain
        {
            private readonly HashSet<Vector2Int> _floors = new();

            public ICollection<Vector2Int> Floors => _floors;

            public void Floor(int minX, int minY, int maxX, int maxY)
            {
                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        _floors.Add(new Vector2Int(x, y));
                    }
                }
            }

            public FloorLiquidTileKind KindAt(TileCoord tile) =>
                _floors.Contains(tile.Grid) ? FloorLiquidTileKind.Floor : FloorLiquidTileKind.Wall;

            public bool IsOpen(TileCoord tile, int side) => true;
        }
    }
}
