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

            Assert.That(MatterAudit.Begin("test.soon", _ledger), Is.False, "one stage every 5 s");
        }
    }
}
