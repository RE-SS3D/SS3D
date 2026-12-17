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

        // The breath carries the plasma into the blood, where its body effect poisons (Decisions 78–79). Any share of it builds,
        // as in /tg/: the liver doesn't bring toxin down while plasma is in the blood (Decision 102; phase 0's pins were 0 at a
        // tenth, 0.6 at half and 3 pure, so under a third of the air never poisoned anyone).
        [TestCase(0.05f, 0.08f)]
        [TestCase(0.224f, 0.35f)]
        [TestCase(0.5f, 0.78f)]
        [TestCase(1f, 1.57f)]
        public void PlasmaInTheAir_BuildsToxinOverAMinute(float plasmaFraction, float toxinAfterAMinute)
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

            var registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>("Assets/Content/Systems/Substances/CoreReagentRegistry.asset");
            registry.Initialize();
            ushort plasma = registry.IndexOf(ReagentIds.Plasma);
            float breathMl = registry.Get(plasma).MolesToVolumeMl(HealthEnvironmentExposure.InhaledPlasmaMoles(plasmaFraction, 1f));
            var blood = new List<MixtureEntry>();
            SystemicPools pools = SystemicPools.Default;
            int ticks = Mathf.RoundToInt(60f / HealthConstants.TickIntervalSeconds);
            for (int tick = 0; tick < ticks; tick++)
            {
                MixtureOperations.Add(blood, plasma, breathMl, float.PositiveInfinity);
                OrganSimulation.TickOrganFunction(pools, organs);
                pools = HealthSimulation.TickPools(pools, zones, organs, atmosphereO2: 1f,
                    toxinRecoveryStopped: BodyChemistry.StopsToxinRecovery(blood, registry));
                pools = BodyChemistry.Metabolise(blood, registry, 1f, HealthConstants.TickIntervalSeconds, pools);
            }

            MatterPin.Within($"toxin.{plasmaFraction}", pools.ToxinConcentration, toxinAfterAMinute, Mathf.Max(0.01f, toxinAfterAMinute * 0.1f));
        }
    }
}
