using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Health;
using SS3D.Systems.Substances;
using SS3D.UI.MachineInterface;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// The matter model's body chemistry (2026-12_matter-model.md phase 3): the stomach feeds the blood more slowly than an
    /// injection, each reagent works on the pools while it is in the blood and is cleared at its own share a second scaled
    /// by the liver, an overdose feeds the toxin pool, lost blood carries its share of the reagents, and the scanner lists
    /// them. The slice: drink a toxin and the toxin pool rises; inject an antitoxin and it falls.
    /// </summary>
    public sealed class MatterBodyChemistryTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";

        private ReagentRegistry _registry;
        private ushort _toxin;
        private ushort _antitoxin;

        [SetUp]
        public void SetUp()
        {
            _registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            Assert.That(_registry, Is.Not.Null);
            _registry.Initialize();
            Assert.That(_registry.TryGetIndex("toxin", out _toxin), Is.True);
            Assert.That(_registry.TryGetIndex("antitoxin", out _antitoxin), Is.True);
        }

        [Test]
        public void Drinking_ReachesTheBlood_ATenthASecond()
        {
            var stomach = new List<MixtureEntry> { new(_toxin, 10f) };
            var blood = new List<MixtureEntry>();

            float moved = BodyChemistry.Absorb(stomach, blood, 1f);

            Assert.That(moved, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(MixtureOperations.GetVolume(blood, _toxin), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(MixtureOperations.GetVolume(stomach, _toxin), Is.EqualTo(9f).Within(1e-4f));
        }

        [Test]
        public void Absorbing_StopsAtTheBloodsCapacity_AndKeepsTheRestInTheStomach()
        {
            var stomach = new List<MixtureEntry> { new(_toxin, 100f) };
            var blood = new List<MixtureEntry> { new(_antitoxin, BodyChemistry.BloodReagentCapacityMl - BodyChemistry.BloodKeptForInjectionsMl - 2f) };

            BodyChemistry.Absorb(stomach, blood, 1f);

            Assert.That(MixtureOperations.GetVolume(blood, _toxin), Is.EqualTo(2f).Within(1e-4f));
            Assert.That(MixtureOperations.GetVolume(stomach, _toxin), Is.EqualTo(98f).Within(1e-4f));
        }

        [TestCase(1f, 0.5f)]
        [TestCase(0.5f, 0.25f)]
        [TestCase(0f, 0f)]
        public void Metabolism_ClearsTheReagentsShare_ScaledByTheLiver(float liver, float cleared)
        {
            var blood = new List<MixtureEntry> { new(_toxin, 10f) };

            BodyChemistry.Metabolise(blood, _registry, liver, 1f, SystemicPools.Default);

            Assert.That(MixtureOperations.GetVolume(blood, _toxin), Is.EqualTo(10f - cleared).Within(1e-4f));
        }

        [Test]
        public void Metabolism_ClearsAtLeastTheFloor_SoADoseEnds()
        {
            var blood = new List<MixtureEntry> { new(_toxin, 0.04f) };

            BodyChemistry.Metabolise(blood, _registry, 1f, 1f, SystemicPools.Default);

            Assert.That(blood, Is.Empty);
        }

        [Test]
        public void AToxin_RaisesTheToxinPool_ByEveryMlInTheBlood()
        {
            var blood = new List<MixtureEntry> { new(_toxin, 10f) };

            SystemicPools pools = BodyChemistry.Metabolise(blood, _registry, 1f, 1f, SystemicPools.Default);

            Assert.That(pools.ToxinConcentration, Is.EqualTo(0.1f).Within(1e-5f));
        }

        [Test]
        public void AnAntitoxin_LowersIt_AndNeverBelowZero()
        {
            var blood = new List<MixtureEntry> { new(_antitoxin, 10f) };
            SystemicPools pools = SystemicPools.Default;
            pools.ToxinConcentration = 0.5f;

            pools = BodyChemistry.Metabolise(blood, _registry, 1f, 1f, pools);
            Assert.That(pools.ToxinConcentration, Is.EqualTo(0.48f).Within(1e-5f));

            pools.ToxinConcentration = 0.001f;
            pools = BodyChemistry.Metabolise(blood, _registry, 1f, 1f, pools);
            Assert.That(pools.ToxinConcentration, Is.Zero);
        }

        [Test]
        public void AnOverdose_FeedsTheToxinPool()
        {
            ReagentDefinition antitoxin = _registry.Get(_antitoxin);
            float over = antitoxin.OverdoseThresholdMl + 10f;
            var under = new List<MixtureEntry> { new(_antitoxin, antitoxin.OverdoseThresholdMl) };
            var overdosed = new List<MixtureEntry> { new(_antitoxin, over) };
            SystemicPools pools = SystemicPools.Default;
            pools.ToxinConcentration = 2f;

            float withoutOverdose = BodyChemistry.Metabolise(under, _registry, 1f, 1f, pools).ToxinConcentration;
            float withOverdose = BodyChemistry.Metabolise(overdosed, _registry, 1f, 1f, pools).ToxinConcentration;

            // The extra 10 mL clears 0.02 more; the overdose adds its share for each of them.
            Assert.That(withOverdose - withoutOverdose, Is.EqualTo((BodyChemistry.OverdoseToxinPerMlSecond * 10f) - 0.02f).Within(1e-5f));
        }

        [Test]
        public void LostBlood_CarriesItsShareOfEveryReagent_AndNothingIsLost()
        {
            var blood = new List<MixtureEntry> { new(_toxin, 10f), new(_antitoxin, 4f) };
            var carried = new List<MixtureEntry>();

            BodyChemistry.TakeShare(blood, 0.25f, carried);

            Assert.That(MixtureOperations.GetVolume(carried, _toxin), Is.EqualTo(2.5f).Within(1e-4f));
            Assert.That(MixtureOperations.GetVolume(carried, _antitoxin), Is.EqualTo(1f).Within(1e-4f));
            Assert.That(MixtureOperations.GetVolume(blood, _toxin), Is.EqualTo(7.5f).Within(1e-4f));
            Assert.That(MixtureOperations.TotalVolumeMl(blood) + MixtureOperations.TotalVolumeMl(carried), Is.EqualTo(14f).Within(1e-4f));
        }

        [Test]
        public void Slice_DrinkAToxin_TheToxinRises_InjectAnAntitoxin_ItFalls()
        {
            Body body = new();
            body.Stomach.Add(new MixtureEntry(_toxin, 10f));
            body.Tick(30);
            float peak = body.Pools.ToxinConcentration;
            MatterPin.Within("slice.toxin.after30s", peak, 0.54f, 0.01f);

            Body untreated = body.Clone();
            body.Blood.Add(new MixtureEntry(_antitoxin, 10f));
            body.Tick(10);
            untreated.Tick(10);

            Assert.That(body.Pools.ToxinConcentration, Is.LessThan(peak), "the antitoxin brings it down");
            Assert.That(body.Pools.ToxinConcentration, Is.LessThan(untreated.Pools.ToxinConcentration - 0.1f),
                "faster than the liver alone");
        }

        [Test]
        public void AFailingLiver_LetsTheSameDrinkDoMoreHarm()
        {
            Body healthy = new();
            Body failing = new(liverPercent: 50f);
            healthy.Stomach.Add(new MixtureEntry(_toxin, 10f));
            failing.Stomach.Add(new MixtureEntry(_toxin, 10f));

            float healthyPeak = 0f;
            float failingPeak = 0f;
            for (int i = 0; i < 120; i++)
            {
                healthy.Tick(1);
                failing.Tick(1);
                healthyPeak = Mathf.Max(healthyPeak, healthy.Pools.ToxinConcentration);
                failingPeak = Mathf.Max(failingPeak, failing.Pools.ToxinConcentration);
            }

            Assert.That(failingPeak, Is.GreaterThan(healthyPeak * 2f));
        }

        [Test]
        public void TheScanner_ListsTheBlood_MostFirst()
        {
            var blood = new List<MixtureEntry> { new(_antitoxin, 0.4f), new(_toxin, 9.6f) };
            HealthScanSnapshot snapshot = default;

            HealthScanSnapshotBuilder.SetBloodstream(ref snapshot, blood, _registry);

            Assert.That(snapshot.BloodReagentNames, Is.EqualTo(new[] { "Toxin", "Antitoxin" }));
            Assert.That(HealthScanSnapshotMapper.BloodstreamText(snapshot.BloodReagentNames, snapshot.BloodReagentMl),
                Is.EqualTo("Toxin  10 mL\nAntitoxin  <1 mL"));
            Assert.That(HealthScanSnapshotMapper.BloodstreamText(null, null), Is.EqualTo("NONE"));
        }

        /// <summary>A healthy body's pools ticked as <see cref="BodyReagents"/> ticks them on health's 1 Hz tick.</summary>
        private sealed class Body
        {
            public readonly List<MixtureEntry> Stomach = new();
            public readonly List<MixtureEntry> Blood = new();
            public SystemicPools Pools = SystemicPools.Default;

            private readonly ZoneDamageState[] _zones = new ZoneDamageState[HealthConstants.ZoneCount];
            private readonly List<OrganState> _organs;
            private ReagentRegistry Registry => AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);

            public Body(float liverPercent = 100f)
            {
                for (int i = 0; i < _zones.Length; i++)
                {
                    _zones[i] = ZoneDamageState.Default;
                }

                OrganState liver = OrganState.Default(OrganType.Liver);
                liver.FunctionPercent = liverPercent;
                _organs = new List<OrganState>
                {
                    OrganState.Default(OrganType.Heart),
                    OrganState.Default(OrganType.LeftLung),
                    OrganState.Default(OrganType.RightLung),
                    liver,
                    OrganState.Default(OrganType.Brain),
                };
            }

            public Body Clone()
            {
                Body copy = new(_organs[3].FunctionPercent) { Pools = Pools };
                copy.Stomach.AddRange(Stomach);
                copy.Blood.AddRange(Blood);
                return copy;
            }

            public void Tick(int seconds)
            {
                for (int i = 0; i < seconds; i++)
                {
                    OrganSimulation.TickOrganFunction(Pools, _organs);
                    Pools = HealthSimulation.TickPools(Pools, _zones, _organs,
                        toxinRecoveryStopped: BodyChemistry.StopsToxinRecovery(Blood, Registry));
                    BodyChemistry.Absorb(Stomach, Blood, HealthConstants.TickIntervalSeconds);
                    float liver = HealthSimulation.GetOrganFunction(_organs, OrganType.Liver, Pools.BloodVolumeRatio) / 100f;
                    Pools = BodyChemistry.Metabolise(Blood, Registry, liver, HealthConstants.TickIntervalSeconds, Pools);
                }
            }
        }
    }
}
