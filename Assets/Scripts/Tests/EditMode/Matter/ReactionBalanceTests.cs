using System.Collections.Generic;
using EditorTests;
using EditorTests.Atmospherics;
using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// What <see cref="MatterLedger.React"/> takes, makes and heats (2026-12_matter-model.md Decisions 96, 98): the moles pass the
    /// audit, and the joules released are in the reservoirs or on the fire account.
    /// </summary>
    public sealed class ReactionBalanceTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";

        private readonly List<GameObject> _objects = new();
        private ReagentRegistry _registry;
        private RecipeTable _recipes;
        private AtmosSimulation _sim;
        private AtmosLedgerSite _cells;
        private MatterLedger _ledger;
        private FloorLiquidTiles _tiles;
        private FloorReservoirs _floor;
        private int _map;

        [SetUp]
        public void SetUp()
        {
            _registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            _registry.Initialize();
            _recipes = new RecipeTable(_registry, _registry.Recipes);
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            _sim = AtmosTestFixtures.CreateSealedRoomSimulation(context, 5, out _map);
            _cells = AtmosTestFixtures.Ledgered(_sim);
            _ledger = _cells.Ledger;

            var kinds = new FloorLiquidKinds(_registry.Definitions);
            var catalog = Resources.Load<FloorLiquidCatalog>(nameof(FloorLiquidCatalog));
            var terrain = new FakeFloorTerrain();
            terrain.Floor(1, 1, 5, 5);
            terrain.WallRing(0, 0, 6, 6);
            _tiles = new FloorLiquidTiles(terrain, new FakeFloorLiquidGrid(terrain), kinds.Traits, catalog.FilmLitres, catalog.Flow,
                catalog.WindFrom, catalog.WindPull, kinds.HeatPerLitre);
            _floor = new FloorReservoirs(_tiles, kinds);
            _ledger.Bind(MatterSiteKind.Floor, _floor);
            MatterAudit.Due = true;
        }

        [TearDown]
        public void TearDown()
        {
            MatterAudit.End();
            MatterAudit.Due = false;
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
        public void AFloorFire_BurnsTheTilesFuelWithTheCellsOxygen_AndHeatsTheCell()
        {
            MatterSite air = Cell(3, 3);
            MatterSite tile = Pour(ReagentIds.WeldingFuel, 1f);
            RecipeRow fire = FuelFireOf(ReagentIds.WeldingFuel);
            ushort oxygen = _registry.IndexOf("oxygen");
            float oxygenBefore = _ledger.AvailableAt(air, oxygen);

            Assert.That(ReactAndBalance(tile, air, fire, 0.5f), Is.EqualTo(0.5f).Within(1e-4f));

            Assert.That(_ledger.AvailableAt(tile, fire.Ingredients[0].Reagent), Is.EqualTo(0.5f * fire.Ingredients[0].Moles).Within(1e-3f));
            Assert.That(oxygenBefore - _ledger.AvailableAt(air, oxygen), Is.EqualTo(4f).Within(1e-3f));
            Assert.That(_ledger.AvailableAt(air, _registry.IndexOf("carbon_dioxide")), Is.EqualTo(4f).Within(1e-3f));
        }

        [Test]
        public void AReaction_StopsAtItsScarcestIngredient()
        {
            MatterSite air = Cell(3, 3);
            MatterSite tile = Pour(ReagentIds.WeldingFuel, 5f);
            _ledger.TransferNow(air, MatterSite.External(MatterAccount.Admin), _registry.IndexOf("oxygen"), AtmosConstants.StationOxygenMoles - 2f);

            Assert.That(ReactAndBalance(tile, air, FuelFireOf(ReagentIds.WeldingFuel), 1f), Is.EqualTo(0.25f).Within(1e-3f), "2 mol of oxygen");
            Assert.That(_ledger.AvailableAt(air, _registry.IndexOf("oxygen")), Is.EqualTo(0f).Within(1e-4f));
        }

        [Test]
        public void ABigPool_ShortOfOxygen_BurnsOnlyWhatItHasOxygenFor()
        {
            MatterSite air = Cell(3, 3);
            MatterSite tile = Pour(ReagentIds.WeldingFuel, 8f);
            ushort oxygen = _registry.IndexOf("oxygen");
            _ledger.TransferNow(air, MatterSite.External(MatterAccount.Admin), oxygen, AtmosConstants.StationOxygenMoles - 0.6f);
            var losses = new FloorLiquidLedgerLosses(_ledger, _floor, new FloorLiquidKinds(_registry.Definitions),
                () => new CellAir(air), () => _recipes);

            float burnt = losses.Burn(tile.Index, _tiles.MixAt(new TileCoord(0, 3, 3)), 8f, 8f, 10f);

            Assert.That(burnt, Is.EqualTo(0.6f / FuelFire.OxygenPerLitre).Within(1e-3f));
            Assert.That(_tiles.LitresAt(new TileCoord(0, 3, 3)), Is.EqualTo(8f - burnt).Within(1e-3f));
            Assert.That(_ledger.AvailableAt(air, oxygen), Is.EqualTo(0f).Within(1e-4f));
        }

        [Test]
        public void AClosedPlace_KeepsWhatItsReactionReleases()
        {
            MatterSite cell = Cell(2, 2);
            _ledger.TransferNow(MatterSite.External(MatterAccount.Admin), cell, _registry.IndexOf("plasma"), 10f);
            _ledger.TryGetHeat(cell, out float before, out _);
            double fire = _ledger.AccountJoules(MatterAccount.Fire);

            Assert.That(ReactAndBalance(cell, default, _recipes.Gas[0], 2f), Is.EqualTo(2f));

            _ledger.TryGetHeat(cell, out float after, out _);
            Assert.That(after, Is.GreaterThan(before + 300f));
            Assert.That(_ledger.AccountJoules(MatterAccount.Fire), Is.EqualTo(fire));
        }

        // One cell's air over the whole floor.
        private sealed class CellAir : ICellAir
        {
            private readonly MatterSite _site;

            public CellAir(MatterSite site) => _site = site;

            public bool TryGetAir(Vector3 world, out float kelvin, out float heatCapacity)
            {
                kelvin = heatCapacity = 0f;
                return false;
            }

            public bool TryGetSite(Vector3 world, out MatterSite site)
            {
                site = _site;
                return true;
            }

            public void ExposeFlame(Vector3 world, float kelvin)
            {
            }
        }

        private MatterSite Cell(int x, int z)
        {
            Assert.That(_cells.TryGetSite(new TileCoord(_map, x, z), out MatterSite site), Is.True);
            return site;
        }

        private MatterSite Pour(string reagent, float litres)
        {
            Assert.That(_tiles.TryCellOf(new TileCoord(0, 3, 3), out int cell), Is.True);
            ushort index = _registry.IndexOf(reagent);
            float moles = _registry.Get(index).VolumeMlToMoles(litres * 1000f);
            Assert.That(_ledger.TransferNow(MatterSite.External(MatterAccount.Admin), MatterSite.Floor(cell), index, moles, 293.15f),
                Is.EqualTo(moles).Within(1e-3f));
            return MatterSite.Floor(cell);
        }

        private RecipeRow FuelFireOf(string reagent)
        {
            Assert.That(_recipes.TryGetFloorFire(_registry.IndexOf(reagent), out RecipeRow fire), Is.True);
            return fire;
        }

        // Reacts under the audit, and holds the joules in both places and on the fire account to what the recipe released.
        private float ReactAndBalance(MatterSite site, MatterSite air, RecipeRow row, float batches)
        {
            double before = Joules(site) + Joules(air) + _ledger.AccountJoules(MatterAccount.Fire);
            double reacted = _ledger.ReactedJoules;
            Assert.That(MatterAudit.Begin("test.react", _ledger), Is.True);
            float ran = _ledger.React(site, air, row, batches);
            Assert.That(MatterAudit.End(), Is.Zero);

            double released = _ledger.ReactedJoules - reacted;
            double after = Joules(site) + Joules(air) + _ledger.AccountJoules(MatterAccount.Fire);
            Assert.That(released, Is.EqualTo(ran * row.JoulesPerBatch).Within(0.01f).Percent);
            Assert.That(after - before, Is.EqualTo(released).Within(0.1f).Percent);
            return ran;
        }

        private double Joules(MatterSite site) =>
            !site.IsNone && _ledger.TryGetHeat(site, out float kelvin, out float capacity) ? (double)kelvin * capacity : 0d;
    }
}
