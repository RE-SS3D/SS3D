using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Examine;
using SS3D.Systems.Health;

namespace EditorTests
{
    /// <summary>
    /// Slice 1 of the health GitBook parity plan: deterministic blood bands above Critical (health.md §2; plan
    /// decisions 8–10). Below 0.8 light-headed; below 0.6 faint and cold, no sprint, ×0.85 speed cap, pale to onlookers.
    /// </summary>
    public class BloodBandTests
    {
        private const string LightHeaded = "I feel light-headed.";
        private const string FaintCold = "I feel faint and cold.";
        private const string Pale = "He looks pale.";

        [TestCase(1f)]
        [TestCase(0.7f)]
        [TestCase(0.6f)]
        public void AboveTheFaintBandSprintAndSpeedAreUntouched(float blood)
        {
            HealthSnapshot snapshot = Build(blood);

            Assert.AreEqual(HealthState.Healthy, snapshot.State);
            Assert.IsTrue(snapshot.CanSprint);
            Assert.AreEqual(1f, snapshot.MovementSpeedMultiplier, 1e-6f);
        }

        [TestCase(0.59f)]
        [TestCase(0.45f)]
        public void BelowTheFaintBandNoSprintAndSpeedCapped(float blood)
        {
            HealthSnapshot snapshot = Build(blood);

            Assert.AreEqual(HealthState.Healthy, snapshot.State);
            Assert.IsFalse(snapshot.CanSprint);
            Assert.AreEqual(HealthConstants.BloodFaintSpeedCap, snapshot.MovementSpeedMultiplier, 1e-6f);
        }

        [Test]
        public void FaintCapMultipliesTheLimbFactor()
        {
            ZoneDamageState[] zones = Zones();
            HealthSimulation.ApplyZoneHit(ref zones[(int)BodyZone.LeftLeg], BodyZone.LeftLeg,
                HealthConstants.SevereThreshold, 0f, BruteType.Piercing);
            float limbFactor = OrganSimulation.ComputeMovementSpeedMultiplier(zones);
            Assert.Less(limbFactor, 1f);

            HealthSnapshot snapshot = Build(0.5f, zones);

            Assert.AreEqual(limbFactor * HealthConstants.BloodFaintSpeedCap, snapshot.MovementSpeedMultiplier, 1e-6f);
        }

        [Test]
        public void FaintCapAndShockStumbleDoNotStack()
        {
            HealthSnapshot snapshot = Build(0.5f, shock: HealthConstants.ShockWarningThreshold + 5f);

            Assert.AreEqual(
                System.Math.Min(HealthConstants.BloodFaintSpeedCap, HealthConstants.ShockStumbleSpeedMultiplier),
                snapshot.MovementSpeedMultiplier,
                1e-6f);
        }

        [TestCase(0.85f, null)]
        [TestCase(0.8f, null)]
        [TestCase(0.79f, LightHeaded)]
        [TestCase(0.6f, LightHeaded)]
        [TestCase(0.59f, FaintCold)]
        [TestCase(0.45f, FaintCold)]
        public void SelfExamineNamesTheBand(float blood, string expected)
        {
            List<string> lines = Examine(Build(blood), self: true);

            Assert.AreEqual(expected == LightHeaded, lines.Contains(LightHeaded), string.Join(" | ", lines));
            Assert.AreEqual(expected == FaintCold, lines.Contains(FaintCold), string.Join(" | ", lines));
        }

        [TestCase(0.7f, false)]
        [TestCase(0.6f, false)]
        [TestCase(0.59f, true)]
        public void OnlookersSeeAFaintBodyAsPale(float blood, bool pale)
        {
            List<string> lines = Examine(Build(blood), self: false);

            Assert.AreEqual(pale, lines.Contains(Pale), string.Join(" | ", lines));
        }

        [Test]
        public void PaleGivesWayToTheShockLine()
        {
            List<string> lines = Examine(Build(0.5f, shock: HealthConstants.ShockWarningThreshold + 5f), self: false);

            Assert.IsFalse(lines.Contains(Pale));
            Assert.IsTrue(lines.Contains("He is pale and shaking."), string.Join(" | ", lines));
        }

        [Test]
        public void SelfNeverGetsThePaleLine()
        {
            List<string> lines = Examine(Build(0.5f), self: true);

            Assert.IsFalse(lines.Any(l => l.Contains("pale")), string.Join(" | ", lines));
        }

        private static HealthSnapshot Build(float blood, ZoneDamageState[] zones = null, float shock = 0f)
        {
            SystemicPools pools = new() { BloodVolumeRatio = blood };
            return HealthSimulation.BuildSnapshot(
                pools, zones ?? Zones(), HealthyOrgans(), new ShockState { Shock = shock }, HealthState.Healthy);
        }

        private static List<string> Examine(HealthSnapshot snapshot, bool self)
        {
            List<ExamineSection> sections = new();
            CharacterExamineHealthBuilder.AppendSections(snapshot, HealthyDetail(), self, sections);
            return sections.Select(s => ExamineKeywordFormatter.StripTags(s.Text)).ToList();
        }

        private static ZoneDamageState[] Zones()
        {
            var zones = new ZoneDamageState[HealthConstants.ZoneCount];
            for (int i = 0; i < zones.Length; i++)
            {
                zones[i] = ZoneDamageState.Default;
            }

            return zones;
        }

        private static OrganState[] HealthyOrgans() => new[]
        {
            OrganState.Default(OrganType.Heart),
            OrganState.Default(OrganType.LeftLung),
            OrganState.Default(OrganType.RightLung),
            OrganState.Default(OrganType.Liver),
            OrganState.Default(OrganType.Brain),
        };

        private static HealthDebugDetail HealthyDetail() => new()
        {
            Brain = OrganState.Default(OrganType.Brain),
            Heart = OrganState.Default(OrganType.Heart),
            LeftLung = OrganState.Default(OrganType.LeftLung),
            RightLung = OrganState.Default(OrganType.RightLung),
            Liver = OrganState.Default(OrganType.Liver),
        };
    }
}
