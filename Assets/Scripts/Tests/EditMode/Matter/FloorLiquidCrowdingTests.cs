using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// A floor tile holds four kinds (2026-12_matter-model.md Decision 85). Liquid past them is never renamed: what has no
    /// place beside stays where it is, the ledger refuses a pour of it, and a trace that keeps a place from another dries off
    /// through the ledger. Found by the perf run's audit with nine kinds on every tile (2026-12-15).
    /// </summary>
    public sealed class FloorLiquidCrowdingTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";
        private const int Side = 5;

        private ReagentRegistry _registry;
        private FloorLiquidKinds _kinds;
        private FakeFloorTerrain _terrain;
        private FloorLiquidTiles _tiles;
        private MatterLedger _ledger;
        private List<ushort> _liquids;

        [SetUp]
        public void SetUp()
        {
            _registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            _registry.Initialize();
            FloorLiquidCatalog catalog = Resources.Load<FloorLiquidCatalog>(nameof(FloorLiquidCatalog));
            _kinds = new FloorLiquidKinds(_registry.Definitions);
            _terrain = new FakeFloorTerrain();
            _terrain.Floor(0, 0, Side - 1, Side - 1);
            _terrain.WallRing(-1, -1, Side, Side);
            _tiles = new FloorLiquidTiles(_terrain, new FakeFloorLiquidGrid(_terrain), _kinds.Traits, catalog.FilmLitres, catalog.Flow,
                catalog.WindFrom, catalog.WindPull, _kinds.HeatPerLitre);
            FloorReservoirs floor = new(_tiles, _kinds);
            _ledger = new MatterLedger(_registry.Count);
            _ledger.Bind(MatterSiteKind.Floor, floor);
            _tiles.Losses = new FloorLiquidLedgerLosses(_ledger, floor, _kinds, () => null);
            _liquids = new List<ushort>();
            for (ushort reagent = 0; reagent < _registry.Count; reagent++)
            {
                if (_kinds.TryGetKind(reagent, out _))
                {
                    _liquids.Add(reagent);
                }
            }

            Assert.That(_liquids.Count, Is.GreaterThanOrEqualTo(9));
            MatterAudit.Due = true;
        }

        [TearDown]
        public void TearDown()
        {
            MatterAudit.End();
            MatterAudit.Due = false;
            _tiles.Dispose();
        }

        [TestCase(0f)]
        [TestCase(6f)]
        public void NineKindsRunningTogether_KeepEveryKindsMoles(float wind)
        {
            for (int y = 0; y < Side; y++)
            {
                for (int x = 0; x < Side; x++)
                {
                    for (int i = 0; i < 4; i++)
                    {
                        Pour(x, y, _liquids[(x + y * Side + i * 2) % 9], 1f + 5f * ((x * 3 + y + i) % 4));
                    }
                }
            }

            _terrain.Wind = new Vector2(wind, 0f);
            float litres = _tiles.TotalLitres;
            for (int step = 0; step < 300; step++)
            {
                Assert.That(MatterAudit.Begin("test.step", _ledger), Is.True);
                _tiles.Step();
                FloorLiquidSurge.Spread(_tiles);
                Assert.That(MatterAudit.End(), Is.Zero, $"step {step}");
            }

            Assert.That(_tiles.TotalLitres, Is.EqualTo(litres).Within(0.1f).Percent, "only traces that kept a place dried off");
        }

        [Test]
        public void AFifthKind_IsRefused_AndStaysWhereItCameFrom()
        {
            for (int i = 0; i < 4; i++)
            {
                Pour(0, 0, _liquids[i], 2f);
            }

            float moles = Moles(_liquids[4], 1f);
            Assert.That(_ledger.TransferNow(MatterSite.External(MatterAccount.Admin), Site(0, 0), _liquids[4], moles, 300f), Is.Zero);
            Assert.That(_ledger.AccountMoles(MatterAccount.Admin, _liquids[4]), Is.Zero);
            Assert.That(_tiles.TotalLitres, Is.EqualTo(8f).Within(1e-3f));

            Pour(0, 0, _liquids[2], 1f);
            Assert.That(_tiles.TotalLitres, Is.EqualTo(9f).Within(1e-3f), "more of a kind it holds still lands");
        }

        [Test]
        public void AKindWithNoPlaceBeside_Stays_WhileTheRestRunsOn()
        {
            for (int i = 0; i < 4; i++)
            {
                Pour(0, 0, _liquids[i], 1f);
            }

            Pour(1, 0, _liquids[0], 20f);
            Pour(1, 0, _liquids[4], 20f);
            _tiles.Step();

            FloorLiquidMix beside = _tiles.MixAt(Tile(0, 0));
            Assert.That(beside.LitresOf(Kind(_liquids[4])), Is.Zero);
            Assert.That(beside.LitresOf(Kind(_liquids[0])), Is.GreaterThan(1f), "what it holds already runs in");
            Assert.That(_tiles.TotalLitres, Is.EqualTo(44f).Within(1e-3f));
        }

        [Test]
        public void ATraceThatKeepsAPlace_DriesOff_AndTheNextKindRunsIn()
        {
            for (int i = 0; i < 4; i++)
            {
                Pour(0, 0, _liquids[i], 1f);
            }

            ushort trace = _liquids[3];
            float drained = Moles(trace, 0.9998f);
            _ledger.TransferNow(Site(0, 0), MatterSite.External(MatterAccount.Admin), trace, drained);
            Pour(1, 0, _liquids[4], 20f);
            for (int step = 0; step < 5; step++)
            {
                Assert.That(MatterAudit.Begin("test.trace", _ledger), Is.True);
                _tiles.Step();
                Assert.That(MatterAudit.End(), Is.Zero);
            }

            Assert.That(_tiles.MixAt(Tile(0, 0)).LitresOf(Kind(_liquids[4])), Is.GreaterThan(0f));
            Assert.That(_ledger.AccountMoles(MatterAccount.Structure, trace), Is.GreaterThan(0d), "with no air over it, to the structure");
        }

        // A shut door pushes its liquid onto the floor beside, which may hold four others: that isn't a move the ledger can
        // refuse, so what there is least of there soaks away to make room.
        [Test]
        public void ADoorShutOnAFifthKind_SoaksTheLeastBesideAway_Booked()
        {
            for (int i = 0; i < 4; i++)
            {
                Pour(0, 0, _liquids[i], 2f + i);
            }

            Assert.That(MatterAudit.Begin("test.crowded", _ledger), Is.True);
            float before = _tiles.TotalLitres;
            float moles = Moles(_liquids[0], 2f);
            Assert.That(_tiles.Pour(Tile(0, 0), Vector2.zero, 0f, new FloorLiquidMix(Kind(_liquids[4]), 3f), 300f), Is.True);
            UnityEngine.TestTools.LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex($"changed reagent {_liquids[4]}'s"));
            Assert.That(MatterAudit.End(), Is.EqualTo(1), "the test's own pour beside the ledger, and nothing else");

            Assert.That(_tiles.TotalLitres, Is.EqualTo(before + 3f - 2f).Within(1e-3f));
            Assert.That(_ledger.AccountMoles(MatterAccount.Structure, _liquids[0]), Is.EqualTo(moles).Within(moles * 1e-4f));
        }

        private static TileCoord Tile(int x, int y) => new(0, x, y);

        private byte Kind(ushort reagent) => _kinds.TryGetKind(reagent, out byte kind) ? kind : (byte)0;

        private float Moles(ushort reagent, float litres) => _registry.Get(reagent).VolumeMlToMoles(litres * 1000f);

        private void Pour(int x, int y, ushort reagent, float litres) =>
            Assert.That(_ledger.TransferNow(MatterSite.External(MatterAccount.Admin), Site(x, y), reagent, Moles(reagent, litres), 300f), Is.GreaterThan(0f));

        private MatterSite Site(int x, int y)
        {
            Assert.That(_tiles.TryCellOf(Tile(x, y), out int cell), Is.True);
            return MatterSite.Floor(cell);
        }
    }
}
