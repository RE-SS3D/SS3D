using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Stamina;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Body network state Phase 4, P4.3 (Documents/architecture/2026-12_body-network-state.md): the server drains stamina in
    /// its movement step, and the owner predicts the drain with <see cref="PredictedExertion"/> from the state each reconcile
    /// carries. The prediction must follow the server's pool tick for tick, so the speed the two steps read agrees.
    /// </summary>
    public class PredictedExertionTests
    {
        private const float Tick = 1f / 30f;

        /// <summary>The server's side of a tick, as <c>StaminaController</c> runs it: the step's drain, or the delayed regen.</summary>
        private static void ServerTick(IStamina pool, ref float sinceSprint, float fraction)
        {
            if (fraction > 0f)
            {
                sinceSprint = 0f;
                pool.ConsumeStamina(fraction * SprintExertion.SprintDrainPerSecond * Tick);
                return;
            }

            sinceSprint += Tick;
            if (SprintExertion.ShouldRegenerate(sinceSprint))
            {
                pool.RechargeStamina(Tick);
            }
        }

        private static float FractionAt(int tick) => tick < 90 ? 1f : tick < 120 ? 0.5f : 0f;

        [Test]
        public void Prediction_FollowsTheServersPool_ThroughASprintAndTheRest()
        {
            IStamina pool = StaminaFactory.Create();
            float sinceSprint = float.MaxValue;
            PredictedExertion predicted = PredictedExertion.From(pool, sinceSprint);
            float peak = 0f;
            for (int tick = 0; tick < 240; tick++)
            {
                ServerTick(pool, ref sinceSprint, FractionAt(tick));
                predicted.Step(FractionAt(tick), Tick);
                Assert.That(predicted.Penalty, Is.EqualTo(pool.ExertionPenalty).Within(1e-5f), $"tick {tick}");
                peak = Mathf.Max(peak, pool.ExertionPenalty);
            }

            Assert.That(peak, Is.GreaterThan(0.3f), "three and a half seconds of sprint drained the pool");
            Assert.That(pool.ExertionPenalty, Is.LessThan(peak), "and the rest after it regenerated some");
        }

        [Test]
        public void Replay_FromAReconciledTick_LandsWhereTheServerIs()
        {
            IStamina pool = StaminaFactory.Create();
            float sinceSprint = float.MaxValue;
            PredictedExertion reconciled = default;
            for (int tick = 0; tick < 240; tick++)
            {
                ServerTick(pool, ref sinceSprint, FractionAt(tick));
                if (tick == 100)
                {
                    reconciled = PredictedExertion.From(pool, sinceSprint);
                }
            }

            for (int tick = 101; tick < 240; tick++)
            {
                reconciled.Step(FractionAt(tick), Tick);
            }

            Assert.That(reconciled.Penalty, Is.EqualTo(pool.ExertionPenalty).Within(1e-5f));
        }

        [Test]
        public void Prediction_StaysWithinThePool()
        {
            PredictedExertion predicted = PredictedExertion.From(StaminaFactory.Create(), 0f);
            for (int tick = 0; tick < 600; tick++)
            {
                predicted.Step(1f, Tick);
            }

            Assert.That(predicted.Penalty, Is.EqualTo(1f));
            for (int tick = 0; tick < 3000; tick++)
            {
                predicted.Step(0f, Tick);
            }

            Assert.That(predicted.Penalty, Is.EqualTo(0f));
        }

        [Test]
        public void Prediction_IsUnknown_UntilTheServerSendsOne()
        {
            Assert.That(default(PredictedExertion).Known, Is.False);
            Assert.That(PredictedExertion.From(StaminaFactory.Create(), 0f).Known, Is.True);
        }

        [Test]
        [TestCase(0f, true, 1f, ExpectedResult = 0f, TestName = "DrainFraction: no keys, no drain")]
        [TestCase(1f, false, 1f, ExpectedResult = 0f, TestName = "DrainFraction: walking, no drain")]
        [TestCase(1f, true, 1f, ExpectedResult = 1f, TestName = "DrainFraction: running, full drain")]
        [TestCase(1f, true, 0f, ExpectedResult = 0f, TestName = "DrainFraction: running into a wall, no drain")]
        public float DrainFraction_FollowsTheGaitTheBodyMoved(float forward, bool running, float movedShare)
        {
            return BodyExertion.DrainFraction(new Vector3(0f, 0f, forward), running, movedShare, 0.3f, 1f);
        }
    }
}
