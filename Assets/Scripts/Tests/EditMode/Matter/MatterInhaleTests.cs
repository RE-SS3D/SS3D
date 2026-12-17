using System.Collections.Generic;
using EditorTests;
using EditorTests.Atmospherics;
using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Health;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// Breathing plasma (2026-12_matter-model.md Decisions 78–79): a breath's plasma leaves its cell for the blood through the
    /// ledger, by the breath's volume, whether the air is breathable or not; plasma in the blood poisons by its body effect.
    /// </summary>
    public sealed class MatterInhaleTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";

        private readonly List<GameObject> _objects = new();
        private ReagentRegistry _registry;
        private AtmosSimulation _sim;
        private AtmosLedgerSite _cells;
        private MatterLedger _ledger;
        private int _map;

        [SetUp]
        public void SetUp()
        {
            _registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            _registry.Initialize();
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            _sim = AtmosTestFixtures.CreateSealedRoomSimulation(context, 5, out _map);
            _cells = AtmosTestFixtures.Ledgered(_sim);
            _ledger = _cells.Ledger;
        }

        [TearDown]
        public void TearDown()
        {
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
        public void PurePlasma_GoesFromTheCellIntoTheBlood_ByTheBreathsVolume()
        {
            TileCoord cell = new(_map, 2, 2);
            var moles = new float[AtmosConstants.DefaultGasCount];
            moles[AtmosConstants.Plasma.Value] = 100f;
            _cells.HoldNow(cell, moles, 293.15f, MatterAccount.Admin);
            Assert.That(_cells.TryGetSite(cell, out MatterSite air), Is.True);
            var blood = new Blood();
            MatterSite bloodSite = MatterSite.Body(_ledger.Holders(MatterSiteKind.Body).Register(blood));

            float moved = HealthEnvironmentExposure.InhalePlasma(_ledger, air, bloodSite, plasmaMoleFraction: 1f, lungFunction01: 1f);

            Assert.That(moved, Is.EqualTo(HealthConstants.BreathAirMolesPerTick).Within(1e-4f), "a whole breath of plasma");
            Assert.That(blood.Plasma, Is.EqualTo(moved).Within(1e-4f), "and all of it in the blood");
            Assert.That(_sim.GetMoles(cell, AtmosConstants.Plasma), Is.EqualTo(100f - moved).Within(1e-3f), "out of the cell");
        }

        [Test]
        public void PlasmaInTheBlood_Poisons_AndTheLiverClearsIt()
        {
            ushort plasma = _registry.IndexOf(ReagentIds.Plasma);
            var blood = new List<MixtureEntry>();
            MixtureOperations.Add(blood, plasma, 20f, float.PositiveInfinity);

            SystemicPools pools = BodyChemistry.Metabolise(blood, _registry, 1f, 1f, SystemicPools.Default);

            Assert.That(pools.ToxinConcentration, Is.GreaterThan(0f), "plasma poisons");
            Assert.That(MixtureOperations.GetVolume(blood, plasma), Is.LessThan(20f), "and the liver clears it");
        }

        [Test]
        public void PlasmaInTheBlood_StopsToxinRecovery_UntilItIsGone()
        {
            var blood = new List<MixtureEntry>();
            MixtureOperations.Add(blood, _registry.IndexOf(ReagentIds.Plasma), 1f, float.PositiveInfinity);
            var zones = new List<ZoneDamageState>();
            for (int i = 0; i < HealthConstants.ZoneCount; i++)
            {
                zones.Add(ZoneDamageState.Default);
            }

            var organs = new List<OrganState>
            {
                OrganState.Default(OrganType.Heart),
                OrganState.Default(OrganType.LeftLung),
                OrganState.Default(OrganType.RightLung),
                OrganState.Default(OrganType.Liver),
                OrganState.Default(OrganType.Brain),
            };
            SystemicPools hurt = HealthSimulation.WithPool(SystemicPools.Default, SystemicPool.Toxin, 0.5f);

            SystemicPools poisoned = BodyChemistry.Metabolise(blood, _registry, 0f, 1f, hurt);
            float before = poisoned.ToxinConcentration;
            poisoned = HealthSimulation.ApplyOxyRelief(poisoned, 0.1f);
            poisoned = HealthSimulation.TickPools(poisoned, zones, organs, toxinRecoveryStopped: BodyChemistry.StopsToxinRecovery(blood, _registry));
            Assert.That(poisoned.ToxinConcentration, Is.EqualTo(before), "no recovery, treated or not");

            blood.Clear();
            SystemicPools clean = HealthSimulation.TickPools(hurt, zones, organs, toxinRecoveryStopped: BodyChemistry.StopsToxinRecovery(blood, _registry));
            Assert.That(clean.ToxinConcentration, Is.LessThan(0.5f), "the liver clears again");
        }

        [TestCase(0f, 0f)]
        [TestCase(0.5f, 0.5f)]
        [TestCase(1f, 1f)]
        [TestCase(1f, 0.25f)]
        public void TheBreathsPlasma_GoesByItsMoleFraction_AndTheLungs(float fraction, float lungs)
        {
            float expected = HealthConstants.BreathAirMolesPerTick * fraction * Mathf.Min(1f, 2f * lungs);

            Assert.That(HealthEnvironmentExposure.InhaledPlasmaMoles(fraction, lungs), Is.EqualTo(expected).Within(1e-6f));
        }

        // Blood that takes what it's given, at body temperature.
        private sealed class Blood : IMatterHolder
        {
            public float Plasma { get; private set; }

            public int LedgerSlot { get; set; } = -1;

            public float Available(ushort reagent) => Plasma;

            public bool Accepts(ushort reagent) => true;

            public float Take(ushort reagent, float moles)
            {
                Plasma -= moles;
                return 0f;
            }

            public void Put(ushort reagent, float moles, float joules) => Plasma += moles;

            public float HeatOf(ushort reagent, float moles, float kelvin) => 0f;

            public bool TryGetHeat(out float kelvin, out float capacity)
            {
                kelvin = 0f;
                capacity = 0f;
                return false;
            }

            public void AddHeat(float joules)
            {
            }
        }
    }
}
