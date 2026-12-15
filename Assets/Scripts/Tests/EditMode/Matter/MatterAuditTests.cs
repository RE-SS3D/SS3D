using System.Collections.Generic;
using System.Text.RegularExpressions;
using EditorTests;
using EditorTests.Atmospherics;
using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// <see cref="MatterAudit"/> (2026-12_matter-model.md Decision 81 (4)): a stage that moves matter only through the ledger
    /// passes its census, and one that writes a reservoir beside it logs an error naming the stage.
    /// </summary>
    public sealed class MatterAuditTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";

        private readonly List<GameObject> _objects = new();
        private AtmosSimulation _sim;
        private AtmosLedgerSite _cells;
        private MatterLedger _ledger;
        private int _map;

        [SetUp]
        public void SetUp()
        {
            AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath).Initialize();
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            _sim = AtmosTestFixtures.CreateSealedRoomSimulation(context, 5, out _map);
            _cells = AtmosTestFixtures.Ledgered(_sim);
            _ledger = _cells.Ledger;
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
        public void AStageThatMovesThroughTheLedger_PassesItsCensus()
        {
            Assert.That(MatterAudit.Begin("test.ledger", _ledger), Is.True);
            _cells.GiveGasNow(new TileCoord(_map, 2, 2), AtmosConstants.Plasma, 40f, 0f, MatterAccount.Admin);
            _cells.TakeGasNow(new TileCoord(_map, 1, 1), AtmosConstants.Oxygen, 5f, MatterAccount.Metabolism);

            Assert.That(MatterAudit.End(), Is.Zero);
        }

        // A station's pipes join on their first tick, inside atmos's audited stage, already filled.
        [Test]
        public void ReservoirsBoundOrUnboundDuringAStage_AreNotDrift()
        {
            _ledger.Unbind(_cells);
            Assert.That(MatterAudit.Begin("test.bind", _ledger), Is.True);
            _ledger.Bind(MatterSiteKind.Cell, _cells);
            Assert.That(MatterAudit.End(), Is.Zero, "joined");

            Assert.That(MatterAudit.Begin("test.unbind", _ledger), Is.True);
            _ledger.Unbind(_cells);
            Assert.That(MatterAudit.End(), Is.Zero, "left");
        }

        [Test]
        public void AWriteBesideTheLedger_IsLogged_NamingTheStage()
        {
            Assert.That(MatterAudit.Begin("test.bypass", _ledger), Is.True);
            // Planted: a reservoir written without the ledger (tests may; SS3D0009 keeps game code from it).
            _sim.TryAddMolesAtTemperature(new TileCoord(_map, 2, 2), AtmosConstants.Plasma, 40f, 293.15f);

            LogAssert.Expect(LogType.Error, new Regex(@"test\.bypass changed reagent \d+'s moles by 40"));
            Assert.That(MatterAudit.End(), Is.EqualTo(1));
        }

        [Test]
        public void AfterAnAudit_TheNextWaitsItsInterval()
        {
            Assert.That(MatterAudit.Begin("test.first", _ledger), Is.True);
            MatterAudit.End();
            MatterAudit.Due = false;

            Assert.That(MatterAudit.Begin("test.first", _ledger), Is.False, "a stage once every 5 s");
        }

        // The first stage of every tick used to be able to take the one shared turn each time (Decision 99).
        [Test]
        public void EveryStageOfATick_GetsItsTurn()
        {
            var turns = new MatterAuditTurns(5f);
            string[] stages = { "atmos", "liquids", "exchange", "reactions" };
            var audits = new Dictionary<string, int>();
            for (float now = 0f; now < 60f; now += 0.2f)
            {
                int inThisTick = 0;
                foreach (string stage in stages)
                {
                    if (turns.IsDue(stage, now))
                    {
                        turns.Taken(stage, now);
                        audits[stage] = audits.GetValueOrDefault(stage) + 1;
                        inThisTick++;
                    }
                }

                Assert.That(inThisTick, Is.LessThanOrEqualTo(1), "censuses don't stack in a frame");
            }

            foreach (string stage in stages)
            {
                Assert.That(audits.GetValueOrDefault(stage), Is.InRange(10, 12), stage);
            }
        }

        // What a recipe should have converted is booked, not what a reservoir did, so a wrong conversion drifts (Decision 98).
        [Test]
        public void ARecipeBookedButNotRun_IsLogged()
        {
            var registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            RecipeRow fire = new RecipeTable(registry, registry.Recipes).Gas[0];
            Assert.That(MatterAudit.Begin("test.wrong", _ledger), Is.True);
            _ledger.Converted(fire, 4f);

            for (int gas = 0; gas < 3; gas++)
            {
                LogAssert.Expect(LogType.Error, new Regex(@"test\.wrong changed reagent \d+'s moles"));
            }

            Assert.That(MatterAudit.End(), Is.EqualTo(3), "plasma, oxygen and carbon dioxide");
        }
    }
}
