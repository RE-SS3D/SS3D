using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Health;
using SS3D.Systems.Substances;
using UnityEditor;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>What the chemist's medicines do in a body (chemistry.md §8; doses in the chemist-medicines plan §5b).</summary>
    public sealed class MedicineDoseTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";

        private ReagentRegistry _registry;
        private List<MixtureEntry> _blood;
        private List<OrganState> _organs;
        private ZoneDamageState[] _zones;
        private SystemicPools _pools;
        private float _liver;

        [SetUp]
        public void SetUp()
        {
            _registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            _registry.Initialize();
            _blood = new List<MixtureEntry>();
            _organs = new List<OrganState> { Organ(OrganType.Brain, 100f), Organ(OrganType.Heart, 100f) };
            _zones = new ZoneDamageState[HealthConstants.ZoneCount];
            _pools = SystemicPools.Default;
            _liver = 1f;
        }

        [Test]
        public void ASyringeOfLibital_HealsAboutSeventyWounds_WhateverTheLiver([Values(0f, 1f)] float liver)
        {
            _liver = liver;
            Hurt(BodyZone.Chest, brute: 60f);
            Hurt(BodyZone.LeftArm, brute: 40f);
            Inject("libital", 15f);

            Run(120);

            Assert.That(TotalBrute(), Is.EqualTo(100f - 71f).Within(2f));
            Assert.That(_zones[(int)BodyZone.Chest].Brute / _zones[(int)BodyZone.LeftArm].Brute, Is.EqualTo(1.5f).Within(0.01f), "shared by damage");
            Assert.That(_blood, Is.Empty);
        }

        [Test]
        public void Aiuri_HealsBurnsOnly()
        {
            Hurt(BodyZone.Chest, brute: 20f, burn: 20f);
            Inject("aiuri", 10f);
            Run(120);

            Assert.That(_zones[(int)BodyZone.Chest].Burn, Is.Zero.Within(0.01f));
            Assert.That(_zones[(int)BodyZone.Chest].Brute, Is.EqualTo(20f));
        }

        [Test]
        public void Healing_NeverReopensABandagedWound_AndSlowsAnOpenOne()
        {
            Hurt(BodyZone.Chest, brute: 60f);
            Hurt(BodyZone.LeftArm, brute: 60f);
            _zones[(int)BodyZone.Chest].BleedingRate = 0f;
            HealthSimulation.RefreshBleeding(ref _zones[(int)BodyZone.LeftArm], BodyZone.LeftArm);
            float open = _zones[(int)BodyZone.LeftArm].BleedingRate;
            Inject("libital", 15f);

            for (int i = 0; i < 120; i++)
            {
                Run(1);
                Assert.That(_zones[(int)BodyZone.Chest].BleedingRate, Is.Zero);
            }

            Assert.That(_zones[(int)BodyZone.LeftArm].BleedingRate, Is.LessThan(open));
        }

        [Test]
        public void ASeveredLimb_GetsNothing()
        {
            Hurt(BodyZone.LeftArm, brute: 80f);
            HealthSimulation.ApplySeverance(ref _zones[(int)BodyZone.LeftArm]);
            Inject("libital", 15f);
            Run(60);

            Assert.That(_zones[(int)BodyZone.LeftArm].Brute, Is.EqualTo(80f));
            Assert.That(_zones[(int)BodyZone.LeftArm].IsSevered, Is.True);
        }

        [Test]
        public void Convermol_LeavesAFifthOfTheDebtItClears_AndNothingWithoutAny()
        {
            _pools.OxyDebt = 0.3f;
            Inject("convermol", 15f);
            Run(120);
            Assert.That(_pools.OxyDebt, Is.Zero);
            Assert.That(_pools.ToxinConcentration, Is.EqualTo(0.06f).Within(1e-3f));

            SetUp();
            Inject("convermol", 15f);
            Run(120);
            Assert.That(_pools.ToxinConcentration, Is.Zero);
        }

        [Test]
        public void SalineGlucose_RestoresBlood()
        {
            _pools.BloodVolumeRatio = 0.5f;
            Inject("saline_glucose", 15f);
            Run(200);
            Assert.That(_pools.BloodVolumeRatio, Is.EqualTo(0.64f).Within(0.01f));
        }

        [Test]
        public void Mannitol_HealsTheBrain_ButNotWithTheHeartStopped()
        {
            _organs[0] = Organ(OrganType.Brain, 50f);
            Inject("mannitol", 10f);
            Run(120);
            Assert.That(_organs[0].FunctionPercent, Is.EqualTo(77.5f).Within(1f));

            _organs[0] = Organ(OrganType.Brain, 50f);
            _organs[1] = Organ(OrganType.Heart, 0f);
            Inject("mannitol", 10f);
            Run(120);
            Assert.That(_organs[0].FunctionPercent, Is.EqualTo(50f));
        }

        [Test]
        public void Epinephrine_HoldsACriticalBody_ButNotAStoppedHeart()
        {
            Inject("epinephrine", 10f);
            Assert.That(BodyChemistry.Holds(_blood, _registry).Critical, Is.True);
            _pools.OxyDebt = HealthConstants.CriticalOxyDebt + 0.1f;

            OrganSimulation.TickOrganFunction(_pools, _organs, held: true);
            Assert.That(_organs[0].FunctionPercent, Is.EqualTo(100f));
            Assert.That(_organs[1].FunctionPercent, Is.EqualTo(100f));

            _organs[1] = Organ(OrganType.Heart, 0f);
            OrganSimulation.TickOrganFunction(_pools, _organs, held: true);
            Assert.That(_organs[0].FunctionPercent, Is.LessThan(100f));

            Run(120);
            Assert.That(BodyChemistry.Holds(_blood, _registry).Critical, Is.True, "two minutes in");
            Run(60);
            Assert.That(BodyChemistry.Holds(_blood, _registry).Critical, Is.False, "three minutes in");
        }

        [TestCase(10f, false, 0, 0)]
        [TestCase(15f, true, 12, 120)]
        [TestCase(30f, true, 4, 189)]
        public void Morphine_SleepsAsLongAsThePlanSays(float ml, bool sleeps, int from, int until)
        {
            Inject("morphine", ml);
            Assert.That(BodyChemistry.Holds(_blood, _registry).Pain, Is.True);
            float level = 0f;
            bool asleep = false;
            int slept = 0;
            int woke = 0;
            for (int second = 1; second <= 400; second++)
            {
                bool was = asleep;
                level = Sedation.Step(level, Sedation.Target(_blood, _registry), 1f);
                asleep = Sedation.IsAsleep(level, asleep);
                slept = !was && asleep ? second : slept;
                woke = was && !asleep ? second : woke;
                Run(1);
            }

            Assert.That(slept > 0, Is.EqualTo(sleeps));
            Assert.That(slept, Is.EqualTo(from).Within(2));
            Assert.That(woke, Is.EqualTo(until).Within(5));
        }

        [Test]
        public void ATraceOfMorphine_DullsNothing()
        {
            Inject("morphine", 1.9f);
            Assert.That(BodyChemistry.Holds(_blood, _registry).Pain, Is.False);
        }

        [Test]
        public void DulledPain_HidesTheirOwnShockAndBleedingAlerts()
        {
            HealthSnapshot hurt = HealthSnapshot.Default;
            hurt.IsBleeding = true;
            hurt.TotalBleedingRate = 2f;
            hurt.Shock = HealthConstants.ShockWarningThreshold;
            Assert.That(HealthAlertStackMapper.Compute(hurt).Bleeding, Is.EqualTo(HealthAlertStackMapper.Severity.Critical));

            hurt.PainDulled = true;
            Assert.That(HealthAlertStackMapper.Compute(hurt).Bleeding, Is.EqualTo(HealthAlertStackMapper.Severity.None));
            Assert.That(HealthAlertStackMapper.Compute(hurt).Shock, Is.EqualTo(HealthAlertStackMapper.Severity.None));
        }

        [Test]
        public void ALittleOverTheLine_Sickens_FarOver_IsCritical()
        {
            Assert.That(PeakToxin("morphine", 30f), Is.Zero);
            Assert.That(PeakToxin("morphine", 50f), Is.InRange(0.05f, 0.5f));
            Assert.That(PeakToxin("morphine", 60f), Is.GreaterThan(HealthConstants.CriticalToxinConcentration));
        }

        [Test]
        public void AnAntitoxinOverdose_PoisonsToo()
        {
            Assert.That(PeakToxin("antitoxin", 30f), Is.Zero);
            Assert.That(PeakToxin("antitoxin", 100f), Is.InRange(0.3f, 0.7f));
            Assert.That(PeakToxin("antitoxin", 150f), Is.GreaterThan(HealthConstants.CriticalToxinConcentration));
        }

        [TestCase("sulfuric_acid", 5f, 0.15f, 0.3f)]
        [TestCase("fluorine", 5f, 0.05f, 0.2f)]
        [TestCase("phenol", 10f, 0.05f, 0.2f)]
        [TestCase("lithium", 25f, 0.3f, 0.7f)]
        public void ALittleRawChemical_Sickens(string id, float ml, float from, float to) =>
            Assert.That(PeakToxin(id, ml), Is.InRange(from, to));

        [Test]
        public void ALotOfARawChemical_IsCritical([Values("sulfuric_acid", "fluorine", "mercury", "phenol", "lithium")] string id) =>
            Assert.That(PeakToxin(id, 50f), Is.GreaterThan(HealthConstants.CriticalToxinConcentration));

        // Toxin at its worst in a healthy body, whose own recovery runs alongside as on the server.
        private float PeakToxin(string id, float ml)
        {
            SetUp();
            foreach (OrganType type in new[] { OrganType.Liver, OrganType.LeftLung, OrganType.RightLung })
            {
                _organs.Add(Organ(type, 100f));
            }

            Inject(id, ml);
            float peak = 0f;
            for (int i = 0; i < 200; i++)
            {
                _pools = HealthSimulation.TickPools(_pools, _zones, _organs);
                Run(1);
                peak = System.Math.Max(peak, _pools.ToxinConcentration);
            }

            return peak;
        }

        private void Run(int seconds)
        {
            for (int i = 0; i < seconds; i++)
            {
                _pools = BodyChemistry.Metabolise(_blood, _registry, _liver, 1f, _pools, out BodyChange change);
                BodyChange.Apply(change, _zones, _organs);
            }
        }

        private void Inject(string id, float ml) => MixtureOperations.Add(_blood, _registry.IndexOf(id), ml, float.PositiveInfinity);

        private void Hurt(BodyZone zone, float brute = 0f, float burn = 0f)
        {
            _zones[(int)zone].Brute = brute;
            _zones[(int)zone].Burn = burn;
            HealthSimulation.RefreshZoneDerivedState(ref _zones[(int)zone], zone);
        }

        private float TotalBrute()
        {
            float total = 0f;
            foreach (ZoneDamageState zone in _zones)
            {
                total += zone.Brute;
            }

            return total;
        }

        private static OrganState Organ(OrganType type, float percent) => new() { Type = type, FunctionPercent = percent };
    }
}
