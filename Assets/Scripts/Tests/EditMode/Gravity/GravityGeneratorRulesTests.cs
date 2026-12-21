using NUnit.Framework;
using SS3D.Systems.Gravity;
using UnityEngine;

namespace EditorTests.Gravity
{
    /// <summary>/tg/ <c>gravitygenerator.dm</c>'s machine process and numbers (design gravity.md §1, §2, §4).</summary>
    public class GravityGeneratorRulesTests
    {
        [Test]
        public void SpinUp_TakesAHundredSeconds_AndGravityComesOnOnlyAtFull()
        {
            GravityGeneratorState state = GravityGeneratorState.Off;
            GravityGeneratorRules.SetBreaker(ref state, true, true);
            Assert.That(state.Charging, Is.EqualTo(GravityChargeState.Charging));

            int steps = 0;
            GravityStep step;
            do
            {
                step = GravityGeneratorRules.Step(ref state);
                steps++;
                if (step != GravityStep.Enabled)
                    Assert.That(state.On, Is.False, $"gravity on early, at {state.Charge}%");
            }
            while (step != GravityStep.Enabled && steps < 200);

            // 50 steps of 2% fill it; the 51st, at full, turns it on.
            Assert.That(steps, Is.EqualTo(51));
            Assert.That(steps * GravityGeneratorRules.ProcessSeconds, Is.EqualTo(102f));
            Assert.That(state.On, Is.True);
            Assert.That(state.Charging, Is.EqualTo(GravityChargeState.Idle));
            Assert.That(GravityGeneratorRules.Step(ref state), Is.EqualTo(GravityStep.None));
        }

        [Test]
        public void LosingPower_RunsItDown_AndGravityHoldsUntilEmpty()
        {
            GravityGeneratorState state = GravityGeneratorState.Running;
            GravityGeneratorRules.SetPower(ref state, false);
            Assert.That(state.Charging, Is.EqualTo(GravityChargeState.Discharging));

            for (int i = 0; i < 50; i++)
            {
                Assert.That(GravityGeneratorRules.Step(ref state), Is.EqualTo(GravityStep.Moved));
                Assert.That(state.On, Is.True);
            }

            Assert.That(state.Charge, Is.EqualTo(0));
            Assert.That(GravityGeneratorRules.Step(ref state), Is.EqualTo(GravityStep.Disabled));
            Assert.That(state.On, Is.False);
        }

        [Test]
        public void BreakerOff_RunsItDown_EvenWithPower()
        {
            GravityGeneratorState state = GravityGeneratorState.Running;
            GravityGeneratorRules.SetBreaker(ref state, false, true);
            Assert.That(state.Breaker, Is.False);
            Assert.That(state.Charging, Is.EqualTo(GravityChargeState.Discharging));
        }

        [Test]
        public void PowerBackMidRunDown_ChargesAgain_WithoutGravityFlickering()
        {
            GravityGeneratorState state = GravityGeneratorState.Running;
            GravityGeneratorRules.SetPower(ref state, false);
            for (int i = 0; i < 10; i++)
                GravityGeneratorRules.Step(ref state);

            GravityGeneratorRules.SetPower(ref state, true);
            GravityStep last = GravityStep.None;
            for (int i = 0; i < 11 && last != GravityStep.Enabled; i++)
            {
                last = GravityGeneratorRules.Step(ref state);
                Assert.That(state.On, Is.True);
            }

            Assert.That(last, Is.EqualTo(GravityStep.Enabled));
            Assert.That(state.Charge, Is.EqualTo(GravityGeneratorRules.FullCharge));
        }

        [Test]
        public void IdleGenerator_DoesNothing()
        {
            GravityGeneratorState running = GravityGeneratorState.Running;
            GravityGeneratorState off = GravityGeneratorState.Off;
            Assert.That(GravityGeneratorRules.Step(ref running), Is.EqualTo(GravityStep.None));
            Assert.That(GravityGeneratorRules.Step(ref off), Is.EqualTo(GravityStep.None));
            Assert.That(GravityGeneratorRules.LightsOn(off), Is.False);
            Assert.That(GravityGeneratorRules.LightsOn(running), Is.True);
        }

        [TestCase(0f, 0f)]
        [TestCase(20f, 0f)]
        [TestCase(60f, 0.5f)]
        [TestCase(100f, 1f)]
        public void CoreLevel_DarkTo20_FullAt100(float charge, float level)
        {
            Assert.That(GravityGeneratorRules.CoreLevel(charge), Is.EqualTo(level).Within(1e-4f));
        }

        [Test]
        public void Rings_DrawInTurn_TheLastClosingAtFullCharge()
        {
            float Fill(float charge, int ring) => GravityGeneratorRules.RingFill(GravityGeneratorRules.CoreLevel(charge), ring);

            // /tg/ startup (21-40): only the outer ring starts.
            Assert.That(Fill(30f, 0), Is.GreaterThan(0f));
            Assert.That(Fill(40f, 1), Is.EqualTo(0f));
            // By activating (61-80) the outer ring is whole and the inner one forming.
            Assert.That(Fill(60f, 0), Is.EqualTo(1f));
            Assert.That(Fill(60f, 2), Is.EqualTo(0f));
            Assert.That(Fill(70f, 2), Is.GreaterThan(0f));
            // Activated at full: every ring whole.
            Assert.That(Fill(99f, 2), Is.LessThan(1f));
            Assert.That(Fill(100f, 2), Is.EqualTo(1f));
        }

        [Test]
        public void Pulse_EveryFourPercent_ThreeTimesInFour()
        {
            Assert.That(GravityGeneratorRules.PulseDue(44, 0.5f), Is.True);
            Assert.That(GravityGeneratorRules.PulseDue(46, 0.5f), Is.False);
            Assert.That(GravityGeneratorRules.PulseDue(44, 0.8f), Is.False);
        }

        [Test]
        public void Station_FloatsOnlyWhenEveryGeneratorIsOff()
        {
            Assert.That(GravityGeneratorRules.StationHasGravity(0, 0), Is.True, "a map with no generator keeps gravity");
            Assert.That(GravityGeneratorRules.StationHasGravity(1, 0), Is.False);
            Assert.That(GravityGeneratorRules.StationHasGravity(2, 1), Is.True);
        }

        [Test]
        public void Station_WithNoGenerator_FollowsTheCommand()
        {
            Assert.That(GravityGeneratorRules.StationHasGravity(0, 0, withoutGenerators: false), Is.False);
            Assert.That(GravityGeneratorRules.StationHasGravity(1, 1, withoutGenerators: false), Is.True, "generators decide where there are any");
        }

        [Test]
        public void Forced_On_IsFullAndGivingGravity()
        {
            GravityGeneratorState state = GravityGeneratorRules.Forced(true, powered: true);
            Assert.That(state.On, Is.True);
            Assert.That(state.Breaker, Is.True);
            Assert.That(state.Charge, Is.EqualTo(GravityGeneratorRules.FullCharge));
            Assert.That(GravityGeneratorRules.Step(ref state), Is.Not.EqualTo(GravityStep.Disabled), "a powered one stays on");
            Assert.That(state.On, Is.True);
        }

        [Test]
        public void Forced_On_WithoutPower_RunsDown()
        {
            GravityGeneratorState state = GravityGeneratorRules.Forced(true, powered: false);
            Assert.That(state.On, Is.True);
            Assert.That(state.Charging, Is.EqualTo(GravityChargeState.Discharging));
        }

        [Test]
        public void Forced_Off_IsEmptyWithTheBreakerDown()
        {
            GravityGeneratorState state = GravityGeneratorRules.Forced(false, powered: true);
            Assert.That(state.On, Is.False);
            Assert.That(state.Breaker, Is.False);
            Assert.That(state.Charge, Is.EqualTo(0));
            GravityGeneratorRules.Step(ref state);
            Assert.That(state.On, Is.False, "it doesn't climb back on its own");
        }

        [TestCase(1f, 0f)]
        [TestCase(3f, 0f)]
        [TestCase(4f, 0.5f)]
        [TestCase(6f, 1.5f)]
        [TestCase(10f, 1.5f)]
        public void HeavyGravity_BrutePerSecond(float gravity, float brute)
        {
            Assert.That(GravityGeneratorRules.BrutePerSecond(gravity), Is.EqualTo(brute).Within(1e-5f));
        }

        [Test]
        public void Field_ReachesTwoTilesFromTheCentreTile()
        {
            Vector3 centre = new(10f, 0.95f, 10f);
            Assert.That(GravityGeneratorRules.InField(centre, new Vector3(12.4f, 0f, 7.6f)), Is.True);
            Assert.That(GravityGeneratorRules.InField(centre, new Vector3(12.6f, 0f, 10f)), Is.False);
            Assert.That(GravityGeneratorRules.InField(centre, new Vector3(10f, 4f, 10f)), Is.False, "a deck above is out of it");
        }
    }
}
