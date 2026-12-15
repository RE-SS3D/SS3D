using NUnit.Framework;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// The floor as ledger sites (<see cref="FloorReservoirs"/>, 2026-12_matter-model.md Decision 65): moles in and out of a
    /// tile through the ledger keep their joules, a pour's inbox lands as one mix at the temperature its joules give, the
    /// floor refuses gases and tiles with no floor, and every account balances.
    /// </summary>
    public sealed class FloorReservoirsTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";

        private ReagentRegistry _registry;
        private FloorLiquidKinds _kinds;
        private FakeFloorTerrain _terrain;
        private FloorLiquidTiles _tiles;
        private FloorReservoirs _floor;
        private MatterLedger _ledger;
        private ushort _water;
        private ReagentDefinition _waterDefinition;

        [SetUp]
        public void SetUp()
        {
            _registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            _registry.Initialize();
            FloorLiquidCatalog catalog = Resources.Load<FloorLiquidCatalog>(nameof(FloorLiquidCatalog));
            _kinds = new FloorLiquidKinds(_registry.Definitions);
            _terrain = new FakeFloorTerrain();
            _terrain.Floor(0, 0, 2, 0);
            _terrain.WallRing(-1, -1, 3, 1);
            _tiles = new FloorLiquidTiles(_terrain, new FakeFloorLiquidGrid(_terrain), _kinds.Traits, catalog.FilmLitres, catalog.Flow,
                catalog.WindFrom, catalog.WindPull, _kinds.HeatPerLitre);
            _floor = new FloorReservoirs(_tiles, _kinds);
            _ledger = new MatterLedger(_registry.Count);
            _ledger.Bind(MatterSiteKind.Floor, _floor);
            _water = _registry.IndexOf(ReagentIds.Water);
            _waterDefinition = _registry.Get(_water);
        }

        [TearDown]
        public void TearDown() => _tiles.Dispose();

        [Test]
        public void APour_FromAnAccount_LandsAtItsKelvin_AndBooksItsMoles()
        {
            MatterSite tile = Site(0);
            float moles = _waterDefinition.VolumeMlToMoles(2000f);
            Assert.That(_ledger.TransferNow(MatterSite.External(MatterAccount.Admin), tile, _water, moles, 330f), Is.EqualTo(moles));

            Assert.That(_tiles.LitresAt(Tile(0)), Is.EqualTo(2f).Within(1e-4f));
            Assert.That(_tiles.KelvinAt(Tile(0)), Is.EqualTo(330f).Within(0.01f));
            Assert.That(_ledger.AvailableAt(tile, _water), Is.EqualTo(moles).Within(moles * 1e-5f));
            Assert.That(_ledger.AccountMoles(MatterAccount.Admin, _water), Is.EqualTo(-moles).Within(moles * 1e-5f));
            Assert.That(_tiles.TotalHeat, Is.EqualTo(-(float)_ledger.AccountJoules(MatterAccount.Admin)).Within(1f), "the joules the account gave");
        }

        [Test]
        public void ATake_CarriesItsShareOfTheHeat_AndLeavesTheTemperature()
        {
            MatterSite tile = Site(0);
            Assert.That(_tiles.Pour(Tile(0), Vector2.zero, 0f, new FloorLiquidMix(Kind(_water), 3f), 350f), Is.True);
            float before = _tiles.TotalHeat;
            float taken = _ledger.TransferNow(tile, MatterSite.External(MatterAccount.Structure), _water, _waterDefinition.VolumeMlToMoles(1000f));

            Assert.That(_waterDefinition.MolesToVolumeMl(taken), Is.EqualTo(1000f).Within(0.01f));
            Assert.That(_tiles.LitresAt(Tile(0)), Is.EqualTo(2f).Within(1e-4f));
            Assert.That(_tiles.KelvinAt(Tile(0)), Is.EqualTo(350f).Within(0.01f));
            Assert.That(before - _tiles.TotalHeat, Is.EqualTo((float)_ledger.AccountJoules(MatterAccount.Structure)).Within(1f));
        }

        [Test]
        public void AnInbox_HoldsWhatCame_UntilItLandsAsOneMix()
        {
            MatterSite tile = Site(1);
            _floor.OpenInbox(tile.Index);
            _ledger.TransferNow(MatterSite.External(MatterAccount.Admin), tile, _water, _waterDefinition.VolumeMlToMoles(1000f), 300f);
            _ledger.TransferNow(MatterSite.External(MatterAccount.Admin), tile, _water, _waterDefinition.VolumeMlToMoles(1000f), 360f);
            Assert.That(_tiles.LitresAt(Tile(1)), Is.EqualTo(0f), "nothing lands while the inbox is open");

            FloorLiquidMix mix = _floor.CloseInbox(out float kelvin);
            Assert.That(mix.Total, Is.EqualTo(2f).Within(1e-4f));
            Assert.That(kelvin, Is.EqualTo(330f).Within(0.01f), "mixed by their heat");
        }

        [Test]
        public void TheFloor_RefusesGases_AndTilesWithNoFloor()
        {
            ushort oxygen = _registry.IndexOf(ReagentIds.Oxygen);
            Assert.That(_ledger.TransferNow(MatterSite.External(MatterAccount.Admin), Site(0), oxygen, 1f, 300f), Is.EqualTo(0f));
            Assert.That(_tiles.TryCellOf(new TileCoord(0, 5, 5), out int wall) && _floor.Accepts(wall, _water), Is.False);
            Assert.That(_ledger.AccountMoles(MatterAccount.Admin, oxygen), Is.EqualTo(0d), "a refused move books nothing");
        }

        private byte Kind(ushort reagent) => _kinds.TryGetKind(reagent, out byte kind) ? kind : (byte)0;

        private static TileCoord Tile(int x) => new(0, x, 0);

        private MatterSite Site(int x)
        {
            Assert.That(_tiles.TryCellOf(Tile(x), out int cell), Is.True);
            return MatterSite.Floor(cell);
        }
    }
}
