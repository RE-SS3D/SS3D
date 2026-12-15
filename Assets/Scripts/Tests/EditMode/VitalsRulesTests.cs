using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Health;
using SS3D.UI.MainHud.Vitals;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The vitals column's pure rules (main-hud.md §5; UI bible <c>GpVitals</c>): /tg/'s health bands and how SS3D's
    /// health maps onto them, the doll's part levels and looks, the internals icon's three states, and the traces.
    /// </summary>
    public class VitalsRulesTests
    {
        [TestCase(100f, VitalsHealthBand.Full)]
        [TestCase(99.6f, VitalsHealthBand.Full)]
        [TestCase(99.4f, VitalsHealthBand.Fine)]
        [TestCase(80.5f, VitalsHealthBand.Fine)]
        [TestCase(80f, VitalsHealthBand.Sore)]
        [TestCase(60f, VitalsHealthBand.Hurt)]
        [TestCase(40f, VitalsHealthBand.Bad)]
        [TestCase(20f, VitalsHealthBand.Worst)]
        [TestCase(0f, VitalsHealthBand.Worst)]
        [TestCase(-60f, VitalsHealthBand.Worst)]
        public void LivingBands_AreTgFifths(float percent, VitalsHealthBand expected)
        {
            Assert.AreEqual(expected, VitalsRules.Band(HealthState.Healthy, percent));
        }

        [Test]
        public void CritAndDead_ComeFromTheBodysState_NotTheNumber()
        {
            Assert.AreEqual(VitalsHealthBand.Crit, VitalsRules.Band(HealthState.Critical, 90f));
            Assert.AreEqual(VitalsHealthBand.Crit, VitalsRules.Band(HealthState.CardiacArrest, 50f));
            Assert.AreEqual(VitalsHealthBand.Dead, VitalsRules.Band(HealthState.Dead, 100f));
            Assert.AreEqual(VitalsHealthBand.Sore, VitalsRules.Band(HealthState.Downed, 70f), "downed is not crit");
        }

        [Test]
        public void HealthPercent_IsHundredLessBruteBurnOxyAndToxin()
        {
            HealthSnapshot vitals = Unhurt();
            HealthDebugDetail detail = default;
            Assert.AreEqual(100f, VitalsRules.HealthPercent(vitals, detail), 0.001f);

            detail.Chest = new ZoneDamageState { Brute = 30f, Burn = 10f };
            detail.LeftLeg = new ZoneDamageState { Brute = 5f };
            Assert.AreEqual(55f, VitalsRules.HealthPercent(vitals, detail), 0.001f);

            vitals.Pools.OxyDebt = HealthConstants.CriticalOxyDebt * 0.25f;
            vitals.Pools.ToxinConcentration = HealthConstants.CriticalToxinConcentration * 0.1f;
            Assert.AreEqual(20f, VitalsRules.HealthPercent(vitals, detail), 0.001f, "each pool counts 100 at its crit line");
        }

        [Test]
        public void HealthPercent_LeavesOutALostLimb()
        {
            HealthSnapshot vitals = Unhurt();
            HealthDebugDetail detail = default;
            detail.LeftArm = new ZoneDamageState { Brute = 60f, IsSevered = true };
            detail.RightArm = new ZoneDamageState { Brute = 25f };
            vitals.SeveredZoneMask = 1 << (int)BodyZone.RightArm;

            Assert.AreEqual(100f, VitalsRules.HealthPercent(vitals, detail), 0.001f);
        }

        [TestCase(0f, 0f, 0)]
        [TestCase(0.4f, 0f, 0)]
        [TestCase(1f, 0f, 1)]
        [TestCase(15f, 5f, 1)]
        [TestCase(15f, 5.5f, 2)]
        [TestCase(0f, 35f, 2)]
        [TestCase(50f, 0f, 3)]
        [TestCase(75f, 0f, 4)]
        [TestCase(95f, 0f, 5)]
        [TestCase(250f, 80f, 5)]
        public void PartLevel_IsDamageOverMaxInFifthsRoundedUp(float brute, float burn, int expected)
        {
            Assert.AreEqual(expected, VitalsRules.PartLevel(brute, burn));
        }

        [Test]
        public void Part_TakesItsLevelsColour_TheWorstBlinkingRed()
        {
            VitalsPart scratched = VitalsRules.Part(new ZoneDamageState { Brute = 15f }, false, false, false, false);
            Assert.AreEqual(VitalsRules.Levels[1], scratched.Color);
            Assert.IsFalse(scratched.Blinks);

            VitalsPart mangled = VitalsRules.Part(new ZoneDamageState { Brute = 95f }, false, false, false, false);
            Assert.AreEqual(VitalsRules.Levels[5], mangled.Color);
            Assert.IsTrue(mangled.Blinks);
            Assert.AreEqual(VitalsRules.WorstBlink, mangled.Blink);
        }

        [Test]
        public void Part_LostBlinksGrey_DisabledIsAChecker_DeadIsGrey()
        {
            VitalsPart lost = VitalsRules.Part(new ZoneDamageState { Brute = 50f, BleedingRate = 1f }, true, true, true, false);
            Assert.AreEqual(VitalsRules.Grey, lost.Color);
            Assert.IsTrue(lost.Blinks);
            Assert.AreEqual(VitalsRules.LostBlink, lost.Blink);
            Assert.IsFalse(lost.Disabled, "lost wins over disabled");
            Assert.IsFalse(lost.Wounded, "a lost part has no outline");

            VitalsPart disabled = VitalsRules.Part(
                new ZoneDamageState { Brute = 70f, Severity = WoundSeverity.Disabled }, false, false, true, false);
            Assert.IsTrue(disabled.Disabled);
            Assert.IsFalse(disabled.Blinks);
            Assert.IsTrue(disabled.Wounded, "a disabled part keeps its wound outline");

            VitalsPart dead = VitalsRules.Part(new ZoneDamageState { Brute = 95f, BleedingRate = 1f }, false, true, true, true);
            Assert.AreEqual(VitalsRules.Grey, dead.Color);
            Assert.IsFalse(dead.Blinks);
            Assert.IsFalse(dead.Disabled);
            Assert.IsFalse(dead.Wounded);
        }

        [Test]
        public void Part_IsWoundedWhenBleedingOrWoundedOrWorse()
        {
            Assert.IsFalse(VitalsRules.Part(new ZoneDamageState { Severity = WoundSeverity.Bruised }, false, false, false, false).Wounded);
            Assert.IsTrue(VitalsRules.Part(new ZoneDamageState { Severity = WoundSeverity.Wound }, false, false, false, false).Wounded);
            Assert.IsTrue(VitalsRules.Part(default, false, true, false, false).Wounded, "the snapshot says it bleeds");
            Assert.IsTrue(VitalsRules.Part(new ZoneDamageState { BleedingRate = 0.25f }, false, false, false, false).Wounded);
        }

        [Test]
        public void Parts_FollowTheSnapshotsMasks()
        {
            HealthSnapshot vitals = Unhurt();
            vitals.DisabledZoneMask = 1 << (int)BodyZone.LeftLeg;
            HealthDebugDetail detail = default;
            detail.Head = new ZoneDamageState { Burn = 45f };
            var parts = new VitalsPart[HealthConstants.ZoneCount];

            VitalsRules.Parts(vitals, detail, parts);

            Assert.AreEqual(VitalsRules.Levels[3], parts[(int)BodyZone.Head].Color);
            Assert.IsTrue(parts[(int)BodyZone.LeftLeg].Disabled);
            Assert.AreEqual(VitalsRules.Levels[0], parts[(int)BodyZone.Groin].Color);
        }

        [Test]
        public void Internals_OffOnAndEmptyTank()
        {
            HealthEnvironmentState breathing = new() { OnInternals = true, TankFill = 0.4f };
            HealthEnvironmentState empty = new() { OnInternals = true, TankFill = 0f };

            Assert.AreEqual(VitalsInternals.Off, VitalsRules.Internals(false, empty));
            Assert.AreEqual(VitalsInternals.On, VitalsRules.Internals(true, breathing));
            Assert.AreEqual(VitalsInternals.Empty, VitalsRules.Internals(true, empty));
            Assert.AreEqual(VitalsInternals.On, VitalsRules.Internals(true, default), "no breath from the tank yet");

            Assert.AreEqual("OFF", VitalsRules.InternalsWord(VitalsInternals.Off));
            Assert.AreEqual("ON", VitalsRules.InternalsWord(VitalsInternals.Empty));
            Assert.AreEqual("Tank empty", VitalsRules.InternalsName(VitalsInternals.Empty));
        }

        [Test]
        public void Traces_RunLeftToRightAcrossTheBoxFromTheBaseline()
        {
            foreach (Vector2[] trace in new[] { VitalsTrace.Sinus, VitalsTrace.Racing })
            {
                Assert.AreEqual(new Vector2(0f, VitalsTrace.Baseline), trace[0]);
                Assert.AreEqual(new Vector2(VitalsTrace.BoxWidth, VitalsTrace.Baseline), trace[trace.Length - 1]);
                for (int i = 1; i < trace.Length; i++)
                {
                    Assert.Greater(trace[i].x, trace[i - 1].x);
                    Assert.That(trace[i].y, Is.InRange(0f, VitalsTrace.BoxHeight));
                }
            }

            Assert.AreSame(VitalsTrace.Racing, VitalsTrace.For(VitalsHealthBand.Bad));
            Assert.AreSame(VitalsTrace.Sinus, VitalsTrace.For(VitalsHealthBand.Hurt));
        }

        [Test]
        public void Slice_CutsTheTraceOnItsLine()
        {
            var stretch = new List<Vector2>();

            VitalsTrace.Slice(VitalsTrace.Sinus, 26.75f, 40f, stretch);
            Assert.AreEqual(26.75f, stretch[0].x, 0.001f);
            Assert.AreEqual(10.25f, stretch[0].y, 0.001f, "halfway up the spike from (25.5, 16.5) to (28, 4)");
            Assert.AreEqual(new Vector2(40f, 10f), stretch[stretch.Count - 1]);

            VitalsTrace.Slice(VitalsTrace.Sinus, -40f, -10f, stretch);
            Assert.IsEmpty(stretch, "the sweep is off the box");
        }

        [Test]
        public void SweepAndPulse_CrossTheirWholeRunEachPeriod()
        {
            Assert.AreEqual(VitalsTrace.SweepFrom, VitalsTrace.SweepPeak(0f));
            Assert.AreEqual(VitalsTrace.SweepTo, VitalsTrace.SweepPeak(1f));
            Assert.AreEqual(1f, VitalsTrace.SweepLight(20f, 20f));
            Assert.AreEqual(0f, VitalsTrace.SweepLight(20f + VitalsTrace.SweepHalfWidth, 20f));

            Assert.AreEqual(-14f, VitalsTrace.PulseStart(0f, 54f, 14f), "enters from the left");
            Assert.AreEqual(54f, VitalsTrace.PulseStart(1f, 54f, 14f), "leaves at the right");
        }

        private static HealthSnapshot Unhurt() => new() { State = HealthState.Healthy, Pools = SystemicPools.Default };
    }
}
