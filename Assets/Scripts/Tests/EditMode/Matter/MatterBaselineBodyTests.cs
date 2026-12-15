using System.Collections.Generic;
using EditorTests;
using EditorTests.Atmospherics;
using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Health;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// The matter model's body baselines (2026-12_matter-model.md, phase 0): a breath swaps O₂ for the same moles of CO₂, and
    /// plasma in the air builds toxin at today's rate. Phase 5 moves the breath onto the exchange ledger and the toxin into
    /// the blood; both must still land here.
    /// </summary>
    public sealed class MatterBaselineBodyTests
    {
        private readonly List<GameObject> _objects = new();

        [TearDown]
        public void TearDown()
        {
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
        public void ABreath_SwapsOxygenForTheSameMolesOfCarbonDioxide_AtTheAirsTemperature()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            using AtmosSimulation sim = AtmosTestFixtures.CreateSealedRoomSimulation(context, 3, out int map);
            TileCoord cell = AtmosTestFixtures.InteriorCoord(map, 3);
            float oxygen = sim.GetMoles(cell, AtmosConstants.Oxygen);
            float carbonDioxide = sim.GetMoles(cell, AtmosConstants.CarbonDioxide);
            float moles = sim.GetTotalMoles();
            Assert.That(sim.TryGetCellDebugInfo(cell, out AtmosCellDebugInfo before), Is.True);

            float request = HealthEnvironmentExposure.BreathOxygenMoles(atmosphereBreathability: 1f, lungFunction01: 1f);
            float taken = HealthEnvironmentExposure.ExchangeBreath(AtmosTestFixtures.Ledgered(sim), cell, request);

            Assert.That(sim.TryGetCellDebugInfo(cell, out AtmosCellDebugInfo after), Is.True);
            MatterPin.Within("breath.request", request, 0.05f, 1e-6f);
            MatterPin.Within("breath.taken", taken, request, 1e-6f);
            Assert.That(sim.GetMoles(cell, AtmosConstants.Oxygen), Is.EqualTo(oxygen - taken).Within(1e-4f));
            Assert.That(sim.GetMoles(cell, AtmosConstants.CarbonDioxide), Is.EqualTo(carbonDioxide + taken).Within(1e-4f));
            Assert.That(sim.GetTotalMoles(), Is.EqualTo(moles).Within(1e-3f), "a breath makes and loses no gas");
            Assert.That(after.Temperature, Is.EqualTo(before.Temperature).Within(1e-3f), "CO₂ goes back at the air's temperature");
        }

        // A healthy liver clears what a tenth of plasma brings in, so it never builds.
        [TestCase(0.1f, 0f)]
        [TestCase(0.5f, 0.6f)]
        [TestCase(1f, 3f)]
        public void PlasmaInTheAir_BuildsToxinOverAMinute_AsItDoesToday(float plasmaFraction, float toxinAfterAMinute)
        {
            ZoneDamageState[] zones = new ZoneDamageState[HealthConstants.ZoneCount];
            for (int i = 0; i < zones.Length; i++)
            {
                zones[i] = ZoneDamageState.Default;
            }

            var organs = new List<OrganState>
            {
                OrganState.Default(OrganType.Heart),
                OrganState.Default(OrganType.LeftLung),
                OrganState.Default(OrganType.RightLung),
                OrganState.Default(OrganType.Liver),
                OrganState.Default(OrganType.Brain),
            };

            SystemicPools pools = SystemicPools.Default;
            float intake = HealthEnvironmentExposure.ToxinIntakeFromPlasma(plasmaFraction);
            int ticks = Mathf.RoundToInt(60f / HealthConstants.TickIntervalSeconds);
            for (int tick = 0; tick < ticks; tick++)
            {
                OrganSimulation.TickOrganFunction(pools, organs);
                pools = HealthSimulation.TickPools(pools, zones, organs, atmosphereO2: 1f, toxinIntake: intake);
            }

            MatterPin.Within($"toxin.{plasmaFraction}", pools.ToxinConcentration, toxinAfterAMinute, 0.01f);
        }
    }
}
