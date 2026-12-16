using System.Collections.Generic;
using EditorTests;
using EditorTests.Atmospherics;
using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// Atmos's own tick under the audit (2026-12_matter-model.md Decisions 98, 99): its fire, what it vents to space and what a
    /// wall or floor change does to a cell's air all reach the books.
    /// </summary>
    public sealed class AtmosTickAuditTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";
        private const int Size = 5;

        private readonly List<GameObject> _objects = new();
        private ReagentRegistry _registry;
        private TileMapTestUtilities.MapContext _context;
        private AtmosSimulation _sim;
        private AtmosLedgerSite _cells;
        private int _map;
        private double _oxygenOfTheBuild;

        [SetUp]
        public void SetUp()
        {
            _registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            _registry.Initialize();
            _context = TileMapTestUtilities.CreateContext(_objects);
            _sim = AtmosTestFixtures.CreateSealedRoomSimulation(_context, Size, Size, out _map,
                AtmosGasReactions.From(new RecipeTable(_registry, _registry.Recipes), _registry));
            _cells = AtmosTestFixtures.Ledgered(_sim);
            _cells.BookOutstanding();
            _oxygenOfTheBuild = _cells.Ledger.AccountMoles(MatterAccount.Structure, _cells.ReagentOf(AtmosConstants.Oxygen.Value));
            MatterAudit.Due = true;
        }

        [TearDown]
        public void TearDown()
        {
            MatterAudit.End();
            MatterAudit.Due = false;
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
        public void AFire_IsBookedByItsRecipe()
        {
            AtmosTestFixtures.IgnitePlasmaFire(_sim, new TileCoord(_map, 3, 3), plasmaMoles: 20f, oxygenMoles: 60f);
            float plasma = AtmosTestFixtures.SumGas(_sim, _map, Size, AtmosConstants.Plasma);

            TicksPassTheAudit(40);

            Assert.That(AtmosTestFixtures.SumGas(_sim, _map, Size, AtmosConstants.Plasma), Is.LessThan(plasma - 5f), "it burned");
        }

        [Test]
        public void ABreach_BooksWhatLeavesToSpace()
        {
            float before = AtmosTestFixtures.SumGas(_sim, _map, Size, AtmosConstants.Oxygen);
            _context.Construction.TryClearTile(new Vector3(Size + 1, 0, 3), TileLayer.Turf, Direction.North);
            _sim.QueueCellRefresh(new TileCoord(_map, Size + 1, 3));

            TicksPassTheAudit(200);

            float lost = before - AtmosTestFixtures.SumGas(_sim, _map, Size, AtmosConstants.Oxygen);
            Assert.That(lost, Is.GreaterThan(0.5f * before), "the room emptied");
            ushort oxygen = _cells.ReagentOf(AtmosConstants.Oxygen.Value);
            MatterLedger ledger = _cells.Ledger;
            double booked = ledger.AccountMoles(MatterAccount.Space, oxygen) + ledger.AccountMoles(MatterAccount.Structure, oxygen);
            Assert.That(booked - _oxygenOfTheBuild, Is.EqualTo(lost).Within(0.1f).Percent);
            Assert.That(ledger.AccountJoules(MatterAccount.Space), Is.GreaterThan(0d), "the gas took its heat along");
        }

        [Test]
        public void AWallBuiltAndRemoved_BooksTheAirItEmptiesAndFills()
        {
            var coord = new TileCoord(_map, 3, 3);
            TileMapTestUtilities.PlaceAirtightWall(_context, new Vector3(3, 0, 3));
            _sim.QueueCellRefresh(coord);
            TicksPassTheAudit(3);

            _context.Construction.TryClearTile(new Vector3(3, 0, 3), TileLayer.Turf, Direction.North);
            _sim.QueueCellRefresh(coord);
            TicksPassTheAudit(10);

            Assert.That(_sim.GetCellPressure(coord), Is.EqualTo(AtmosConstants.StandardPressure).Within(2f));
        }

        private void TicksPassTheAudit(int ticks)
        {
            for (int tick = 0; tick < ticks; tick++)
            {
                Assert.That(MatterAudit.Begin("test.atmos", _cells.Ledger), Is.True);
                _sim.Tick(AtmosConstants.TickInterval);
                Assert.That(MatterAudit.End(), Is.Zero, $"tick {tick}, before it is booked");

                MatterAudit.Begin("test.books", _cells.Ledger);
                _cells.BookOutstanding();
                Assert.That(MatterAudit.End(), Is.Zero, $"tick {tick}, booked");
            }
        }
    }
}
