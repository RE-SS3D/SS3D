using System.Collections.Generic;
using NUnit.Framework;
using EditorTests;
using EditorTests.Atmospherics;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// Phase changes and heat between the floor and the air (2026-12_matter-model.md Decisions 68–70, 77): what dries or boils
    /// off a floor goes into its cell as vapour through the ledger, boiling takes real latent heat, the air gives vapour to the
    /// walls below 303 K and condenses its excess over saturation onto the floor, plasma never condenses, a wet tile and its
    /// air trade heat both ways, and every joule is booked.
    /// A sealed 5 × 5 room of station air over a 5 × 5 floor, both on one ledger.
    /// </summary>
    public sealed class MatterPhaseChangeTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";

        private readonly List<GameObject> _objects = new();
        private ReagentRegistry _registry;
        private FloorLiquidKinds _kinds;
        private AtmosSimulation _sim;
        private AtmosLedgerSite _cells;
        private MatterLedger _ledger;
        private FakeFloorTerrain _terrain;
        private FloorLiquidTiles _tiles;
        private FloorReservoirs _floor;
        private AtmosCondensation _condensation;
        private int _map;
        private byte _water;
        private ushort _waterReagent;

        [SetUp]
        public void SetUp()
        {
            _registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            _registry.Initialize();
            _kinds = new FloorLiquidKinds(_registry.Definitions);
            Assert.That(_kinds.TryGetKind(ReagentIds.Water, out _water), Is.True);
            _waterReagent = _registry.IndexOf(ReagentIds.Water);

            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            _sim = AtmosTestFixtures.CreateSealedRoomSimulation(context, 5, out _map);
            _cells = AtmosTestFixtures.Ledgered(_sim);
            _ledger = _cells.Ledger;

            var catalog = Resources.Load<FloorLiquidCatalog>(nameof(FloorLiquidCatalog));
            _terrain = new FakeFloorTerrain();
            _terrain.Floor(1, 1, 5, 5);
            _terrain.WallRing(0, 0, 6, 6);
            _tiles = new FloorLiquidTiles(_terrain, new FakeFloorLiquidGrid(_terrain), _kinds.Traits, catalog.FilmLitres, catalog.Flow,
                catalog.WindFrom, catalog.WindPull, _kinds.HeatPerLitre);
            _floor = new FloorReservoirs(_tiles, _kinds);
            _ledger.Bind(MatterSiteKind.Floor, _floor);
            var air = new RoomAir(this);
            _tiles.Losses = new FloorLiquidLedgerLosses(_ledger, _floor, _kinds, () => air);
            _condensation = new AtmosCondensation { Floor = new RoomFloor(this) };
        }

        [TearDown]
        public void TearDown()
        {
            _tiles.Dispose();
            _sim.Dispose();
            foreach (GameObject made in _objects)
            {
                if (made != null)
                {
                    Object.DestroyImmediate(made);
                }
            }

            _objects.Clear();
        }

        [Test]
        public void WaterBoilingOffAFloor_RaisesItsCellsVapour_ByTheMolesItLoses_AndBooksItsLatentHeat()
        {
            TileCoord tile = Floor(3, 3);
            Assert.That(_tiles.Pour(tile, Vector2.zero, 0f, new FloorLiquidMix(_water, 1f), 400f), Is.True);
            double before = Joules();
            var heat = new FloorLiquidHeat(_tiles, _kinds.Traits, _kinds.Points, new StillAir(400f, pressure: 0f));

            heat.Feel(0.5f);

            float lost = 1f - _tiles.LitresAt(tile);
            float moles = _registry.Get(_waterReagent).VolumeMlToMoles(lost * 1000f);
            Assert.That(lost, Is.GreaterThan(0f), "it boiled");
            Assert.That(_sim.GetMoles(Air(3, 3), AtmosConstants.WaterVapour), Is.EqualTo(moles).Within(moles * 1e-4f), "its vapour is in its cell");
            Assert.That(_tiles.KelvinAt(tile), Is.EqualTo(373.15f).Within(0.05f), "boiling holds it at its boiling point");
            Assert.That(Joules() + _ledger.AccountJoules(MatterAccount.Structure), Is.EqualTo(before).Within(64d), "every joule is booked");
            Assert.That(_ledger.AccountJoules(MatterAccount.Structure), Is.GreaterThan(moles * 40650f * 0.99f), "its latent heat");
        }

        [Test]
        public void WaterRunningIntoSpace_IsBookedToSpace_NotDropped()
        {
            // The room's east wall goes: what runs over that edge leaves the station.
            for (int z = 1; z <= 5; z++)
            {
                _terrain.Kinds[new Vector2Int(6, z)] = FloorLiquidTileKind.Space;
            }

            Assert.That(_tiles.Pour(Floor(5, 3), Vector2.zero, 0f, new FloorLiquidMix(_water, 30f), 293.15f), Is.True);
            double before = _ledger.Census(_waterReagent);
            for (int i = 0; i < 50; i++)
            {
                _tiles.Step();
            }

            Assert.That(_ledger.AccountMoles(MatterAccount.Space, _waterReagent), Is.GreaterThan(100d), "it ran out into space");
            Assert.That(_ledger.Census(_waterReagent), Is.EqualTo(before).Within(before * 1e-4d), "every mole is booked");
        }

        [Test]
        public void AFloorThatGoes_TakesItsWaterToSpace()
        {
            TileCoord tile = Floor(3, 3);
            Assert.That(_tiles.Pour(tile, Vector2.zero, 0f, new FloorLiquidMix(_water, 0.5f), 293.15f), Is.True);
            double before = _ledger.Census(_waterReagent);

            _terrain.Kinds[new Vector2Int(3, 3)] = FloorLiquidTileKind.Space;
            _tiles.Recheck();

            Assert.That(_tiles.LitresAt(tile), Is.Zero);
            Assert.That(_ledger.AccountMoles(MatterAccount.Space, _waterReagent), Is.EqualTo(before).Within(before * 1e-4d));
        }

        [Test]
        public void ALitreInTheSealedRoom_DriesInItsPinnedTime_IntoTheAir_AndASecondToo()
        {
            TileCoord tile = Floor(3, 3);
            Assert.That(_tiles.Pour(tile, Vector2.zero, 0f, new FloorLiquidMix(_water, 1f), 293.15f), Is.True);
            MatterPin.Within("dry.room.ledger.first", DrySeconds(), 147f, 1f);
            Assert.That(_tiles.Pour(tile, Vector2.zero, 0f, new FloorLiquidMix(_water, 1f), 293.15f), Is.True);
            MatterPin.Within("dry.room.ledger.second", DrySeconds(), 147f, 1f);

            float poured = _registry.Get(_waterReagent).VolumeMlToMoles(2000f);
            float vapour = 0f;
            _sim.ForEachCoord(coord => vapour += _sim.GetMoles(coord, AtmosConstants.WaterVapour));
            Assert.That(vapour + (float)_ledger.AccountMoles(MatterAccount.Structure, _waterReagent), Is.EqualTo(poured).Within(poured * 1e-3f),
                "what dried is in the air or the walls");
            Assert.That(_ledger.AccountMoles(MatterAccount.Structure, _waterReagent), Is.GreaterThan(0d), "the walls took the damp");
        }

        [Test]
        public void AColdRoomsVapour_CondensesOntoItsFloor_FrozenBelowFreezing()
        {
            TileCoord cell = Air(3, 3);
            _sim.SetTemperature(cell, 260f);
            _ledger.TransferNow(MatterSite.External(MatterAccount.Admin), Site(cell), _waterReagent, 4f, 260f);
            float saturated = MatterPhase.SaturationMoles(260f, 373.15f, 40650f, AtmosConstants.CellVolume * 1000f);

            _condensation.ServerTick(_cells, AtmosConstants.TickInterval);

            float sink = MatterPhase.SinkMolesPerSecond * AtmosConstants.TickInterval;
            float dropped = _registry.Get(_waterReagent).VolumeMlToMoles(_tiles.LitresAt(Floor(3, 3)) * 1000f);
            Assert.That(dropped, Is.EqualTo(4f - sink - saturated).Within(0.01f), "the excess over saturation, on its floor");
            Assert.That(_sim.GetMoles(cell, AtmosConstants.WaterVapour), Is.EqualTo(saturated).Within(0.01f));
            Assert.That(_tiles.KelvinAt(Floor(3, 3)), Is.EqualTo(260f).Within(0.5f), "at the cell's temperature");

            var heat = new FloorLiquidHeat(_tiles, _kinds.Traits, _kinds.Points, new StillAir(260f, pressure: 101.325f));
            for (int i = 0; i < 20; i++)
            {
                heat.Feel(0.5f);
            }

            Assert.That(_tiles.FrozenAt(Floor(3, 3)), Is.GreaterThan(0f), "frozen below its freezing point");
        }

        [Test]
        public void ALittleVapourOverSaturation_StaysInTheAir()
        {
            TileCoord cell = Air(3, 3);
            float saturated = MatterPhase.SaturationMoles(310f, 373.15f, 40650f, AtmosConstants.CellVolume * 1000f);
            _sim.SetTemperature(cell, 310f);
            _ledger.TransferNow(MatterSite.External(MatterAccount.Admin), Site(cell), _waterReagent, saturated + 1f, 310f);

            _condensation.ServerTick(_cells, AtmosConstants.TickInterval);

            Assert.That(_tiles.Count, Is.Zero, "under 1.11 mol over saturation drops nothing");
            Assert.That(_sim.GetMoles(cell, AtmosConstants.WaterVapour), Is.EqualTo(saturated + 1f).Within(1e-3f), "and above 303 K the walls take none");
        }

        [Test]
        public void Plasma_NeverCondenses()
        {
            TileCoord cell = Air(3, 3);
            _sim.SetTemperature(cell, 90f);
            _ledger.TransferNow(MatterSite.External(MatterAccount.Admin), Site(cell), CoreReagentsIndex(ReagentIds.Plasma), 20f, 90f);

            _condensation.ServerTick(_cells, AtmosConstants.TickInterval);

            Assert.That(_tiles.Count, Is.Zero);
            Assert.That(_sim.GetMoles(cell, AtmosConstants.Plasma), Is.EqualTo(20f).Within(1e-3f));
        }

        [Test]
        public void Boiling_IsHeldToTheHeatAboveTheBoilingPoint()
        {
            // 1 L of water (4,183 J/K) 10 K over: 41,830 J boils 1.03 mol, though the rate allows 30.
            Assert.That(MatterPhase.BoilMoles(30f, 383.15f, 373.15f, 4183f, 40650f), Is.EqualTo(41830f / 40650f).Within(1e-3f));
            Assert.That(MatterPhase.BoilMoles(0.5f, 383.15f, 373.15f, 4183f, 40650f), Is.EqualTo(0.5f), "or the rate, if less");
            Assert.That(MatterPhase.BoilMoles(30f, 373.15f, 373.15f, 4183f, 40650f), Is.Zero, "nothing at the boiling point");
        }

        [Test]
        public void AHotSpill_WarmsItsAir_AndTheHeatBetweenThemIsKept()
        {
            TileCoord tile = Floor(3, 3);
            Assert.That(_tiles.Pour(tile, Vector2.zero, 0f, new FloorLiquidMix(_water, 5f), 350f), Is.True);
            double before = Joules();
            Assert.That(_sim.TryGetCellTemperature(Air(3, 3), out float airBefore), Is.True);

            Exchange(seconds: 10f);

            Assert.That(_sim.TryGetCellTemperature(Air(3, 3), out float airAfter), Is.True);
            Assert.That(airAfter, Is.GreaterThan(airBefore + 20f), "the spill warmed its air");
            Assert.That(_tiles.KelvinAt(tile), Is.LessThan(350f), "and cooled");
            Assert.That(Joules(), Is.EqualTo(before).Within(64d), "what one lost the other got");
        }

        [Test]
        public void APourIntoThinColdAir_WarmsTheAir_RatherThanFreezing()
        {
            TileCoord cell = Air(3, 3);
            var thin = new float[AtmosConstants.DefaultGasCount];
            thin[AtmosConstants.Oxygen.Value] = 0.02f;
            thin[AtmosConstants.Nitrogen.Value] = 0.08f;
            _cells.HoldNow(cell, thin, 173f, MatterAccount.Admin);
            Assert.That(_tiles.Pour(Floor(3, 3), Vector2.zero, 0f, new FloorLiquidMix(_water, 1f), 293.15f), Is.True);

            Exchange(seconds: 10f);

            Assert.That(_tiles.KelvinAt(Floor(3, 3)), Is.GreaterThan(290f), "thin air can't freeze a litre (Decision 61's case)");
            Assert.That(_sim.TryGetCellTemperature(cell, out float air) ? air : 0f, Is.GreaterThan(285f), "it takes the water's temperature");
        }

        // The exchange stage alone: every wet tile's heat link with its air, granted.
        private void Exchange(float seconds)
        {
            var air = new RoomAir(this);
            for (float passed = 0f; passed < seconds; passed += MatterTick.Seconds)
            {
                FloorLiquidAirLink.Post(_ledger, _tiles, air, MatterTick.Seconds);
                _ledger.Exchange();
            }
        }

        private float DrySeconds()
        {
            float passed = 0f;
            while (passed < 2000f && _tiles.Count > 0)
            {
                _tiles.Age(1f);
                for (int tick = 0; tick < 5; tick++)
                {
                    _sim.Tick(AtmosConstants.TickInterval);
                    _condensation.ServerTick(_cells, AtmosConstants.TickInterval);
                }

                passed++;
            }

            return passed;
        }

        private ushort CoreReagentsIndex(string id) => _registry.IndexOf(id);

        private double Joules()
        {
            float floor = _tiles.TotalHeat;
            return floor + (double)_sim.GetTotalThermalEnergy();
        }

        private static TileCoord Floor(int x, int z) => new(0, x, z);

        private TileCoord Air(int x, int z) => new(_map, x, z);

        private MatterSite Site(TileCoord cell)
        {
            Assert.That(_cells.TryGetSite(cell, out MatterSite site), Is.True);
            return site;
        }

        private sealed class RoomAir : ICellAir
        {
            private readonly MatterPhaseChangeTests _room;

            public RoomAir(MatterPhaseChangeTests room) => _room = room;

            public bool TryGetAir(Vector3 world, out float kelvin, out float heatCapacity)
            {
                kelvin = 0f;
                heatCapacity = 0f;
                return false;
            }

            public bool TryGetSite(Vector3 world, out MatterSite site) =>
                _room._cells.TryGetSite(_room.Air(Mathf.RoundToInt(world.x), Mathf.RoundToInt(world.z)), out site);

            public void ExposeFlame(Vector3 world, float kelvin)
            {
            }
        }

        private sealed class RoomFloor : ICellFloor
        {
            private readonly MatterPhaseChangeTests _room;

            public RoomFloor(MatterPhaseChangeTests room) => _room = room;

            public bool TryGetSite(Vector3 world, out MatterSite site)
            {
                site = default;
                if (!_room._tiles.TryCellOf(Floor(Mathf.RoundToInt(world.x), Mathf.RoundToInt(world.z)), out int cell)
                    || !_room._tiles.HasFloorAt(cell))
                {
                    return false;
                }

                site = MatterSite.Floor(cell);
                return true;
            }
        }

        private sealed class StillAir : IFloorLiquidAir
        {
            private readonly float _kelvin;
            private readonly float _pressure;

            public StillAir(float kelvin, float pressure)
            {
                _kelvin = kelvin;
                _pressure = pressure;
            }

            public float TemperatureAt(TileCoord tile) => _kelvin;

            public float OxygenAt(TileCoord tile) => 20f;

            public float PressureAt(TileCoord tile) => _pressure;

            public Vector2 WindAt(TileCoord tile) => Vector2.zero;

            public void Burnt(TileCoord tile, float litres)
            {
            }
        }
    }
}
