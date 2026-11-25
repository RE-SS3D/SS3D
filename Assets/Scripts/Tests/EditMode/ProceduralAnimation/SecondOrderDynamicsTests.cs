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
    }
}
