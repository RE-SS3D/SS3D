using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEngine;

namespace EditorTests
{
    public class SecondOrderDynamicsTests
    {
        private const float Dt = 1f / 60f;

        [Test]
        public void Step_SettlesOnTheTarget()
        {
            SecondOrderFloat value = default;
            value.Reset(0f);
            SpringShape shape = new(2f, 0.6f, 0f);

            for (int i = 0; i < 300; i++)
            {
                value.Update(1f, Dt, shape);
            }

            Assert.AreEqual(1f, value.Value, 0.001f);
        }

        [Test]
        public void UnderDamped_OvershootsBeforeSettling()
        {
            SecondOrderFloat value = default;
            value.Reset(0f);
            SpringShape shape = new(2f, 0.3f, 0f);
            float peak = 0f;

            for (int i = 0; i < 120; i++)
            {
                peak = Mathf.Max(peak, value.Update(1f, Dt, shape));
            }

            Assert.That(peak, Is.GreaterThan(1.1f));
        }

        [Test]
        public void CriticallyDamped_DoesNotOvershoot()
        {
            SecondOrderFloat value = default;
            value.Reset(0f);
            SpringShape shape = new(2f, 1f, 0f);
            float peak = 0f;

            for (int i = 0; i < 300; i++)
            {
                peak = Mathf.Max(peak, value.Update(1f, Dt, shape));
            }

            Assert.That(peak, Is.LessThanOrEqualTo(1.0001f));
        }

        [Test]
        public void ResponseTwo_FollowsASteadyRampWithoutLag()
        {
            SecondOrderVector value = default;
            SpringShape shape = new(2f, 0.5f, 2f);
            Vector3 velocity = new(0f, 0f, 1.5f);
            Vector3 target = Vector3.zero;
            value.Reset(target);

            for (int i = 0; i < 600; i++)
            {
                target += velocity * Dt;
                value.Update(target, Dt, shape);
            }

            Assert.That(Vector3.Distance(value.Value, target), Is.LessThan(0.01f));
        }

        [Test]
        public void LongFrames_StayStable()
        {
            SecondOrderFloat value = default;
            value.Reset(0f);
            SpringShape shape = new(8f, 0.2f, 2f);

            for (int i = 0; i < 50; i++)
            {
                value.Update(i % 2 == 0 ? 1f : -1f, 0.5f, shape);
            }

            Assert.IsFalse(float.IsNaN(value.Value));
            Assert.That(Mathf.Abs(value.Value), Is.LessThan(10f));
        }

        [TestCase(6f, 0.5f)]
        [TestCase(5f, 1f)]
        [TestCase(4.83f, 1.3f)]
        public void Kick_PeaksWhereItsShapeSays_ThenSettles(float frequency, float damping)
        {
            SpringShape shape = new(frequency, damping, 0f);
            SpringKick kick = default;
            kick.Kick(1f / SpringKick.PeakPerSpeed(shape));
            float peak = 0f;
            float peakTime = 0f;
            const float step = 0.0005f;
            for (float t = step; t < 2f; t += step)
            {
                float value = kick.Step(step, shape);
                if (value > peak)
                {
                    peak = value;
                    peakTime = t;
                }
            }

            Assert.That(peak, Is.EqualTo(1f).Within(0.001f), "A kick sized by PeakPerSpeed peaks at 1.");
            Assert.That(peakTime, Is.EqualTo(SpringKick.PeakSeconds(shape)).Within(0.001f));
            Assert.That(Mathf.Abs(kick.Value), Is.LessThan(0.001f), "Settled two seconds on.");
            Assert.That(Mathf.Abs(kick.Velocity), Is.LessThan(0.01f));
        }

        [TestCase(0.5f)]
        [TestCase(1f)]
        [TestCase(1.3f)]
        public void Kick_MovesTheSameAtAnyFrameRate(float damping)
        {
            SpringShape shape = new(4f, damping, 0f);
            float[] frameRates = { 20f, 60f, 144f };
            float[] values = new float[frameRates.Length];
            for (int r = 0; r < frameRates.Length; r++)
            {
                SpringKick kick = default;
                kick.Kick(3f);
                int frames = Mathf.RoundToInt(0.25f * frameRates[r]);
                for (int i = 0; i < frames; i++)
                {
                    kick.Step(1f / frameRates[r], shape);
                }

                values[r] = kick.Value;
            }

            SpringKick once = default;
            once.Kick(3f);
            once.Step(0.25f, shape);
            foreach (float value in values)
            {
                Assert.That(value, Is.EqualTo(once.Value).Within(1e-4f), "Stepped exactly: the frame rate does not change where it is.");
            }
        }

        [Test]
        public void Kicks_AddUp_WhenTheyLandBeforeTheLastHasSettled()
        {
            SpringShape shape = new(4.83f, 1.3f, 0f);
            float lone = 0f;
            float burst = 0f;
            SpringKick single = default;
            SpringKick two = default;
            single.Kick(1f);
            two.Kick(1f);
            for (int i = 0; i < 60; i++)
            {
                if (i == 7)
                {
                    two.Kick(1f);
                }

                lone = Mathf.Max(lone, single.Step(1f / 60f, shape));
                burst = Mathf.Max(burst, two.Step(1f / 60f, shape));
            }

            Assert.That(burst, Is.GreaterThan(lone * 1.2f), "The second kick lands on what is left of the first.");
        }
    }
}
