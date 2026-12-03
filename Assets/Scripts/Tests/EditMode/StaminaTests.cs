using NUnit.Framework;
using SS3D.Systems.Stamina;
using UnityEngine;

namespace EditorTests
{
    public class StaminaTests
    {
        [Test]
        public void CanCommenceInteraction_AlwaysTrue_EvenWhenEmpty()
        {
            IStamina sut = StaminaFactory.Create(10f);
            sut.ConsumeStamina(10f);
            Assert.IsTrue(sut.CanCommenceInteraction);
            Assert.IsTrue(sut.CanContinueInteraction);
        }

        [Test]
        public void ConsumeStamina_TracksOverdrawPastEmpty()
        {
            IStamina sut = StaminaFactory.Create(10f);
            sut.ConsumeStamina(12f);
            Assert.AreEqual(0f, sut.CurrentAbsolute, 0.001f);
            Assert.AreEqual(2f, sut.LastOverdraw, 0.001f);
        }

        [Test]
        [TestCase(0f, 1f)]
        [TestCase(7f, 0.3f)]
        [TestCase(100f, 0f)]
        public void ConsumeStaminaCorrectlyReducesTheStaminaValue(float staminaToDeplete, float expectedResult)
        {
            IStamina sut = StaminaFactory.Create(10f);
            sut.ConsumeStamina(staminaToDeplete);
            Assert.AreEqual(expectedResult, sut.Current, 0.001f);
        }

        [Test]
        [TestCase(0f, 0f)]
        [TestCase(0.7f, 0.7f)]
        [TestCase(100f, 1f)]
        public void RechargingStaminaCorrectlyRestoresTheStaminaValue(float secondsToRecharge, float expectedResult)
        {
            IStamina sut = StaminaFactory.Create(10f, 1f);
            sut.ConsumeStamina(10f);
            sut.RechargeStamina(secondsToRecharge);
            Assert.AreEqual(expectedResult, sut.Current, 0.001f);
        }

        [Test]
        public void ApplyModifiers_ReducesMaxFromEncumbrance()
        {
            IStamina sut = StaminaFactory.Create(10f, 0.08f);
            sut.ApplyModifiers(maxScale: 0.5f, regenScale: 1f);
            Assert.AreEqual(5f, sut.Max, 0.001f);
        }

        [Test]
        public void ApplyModifiers_PreservesAbsoluteCurrentAcrossRefresh()
        {
            IStamina sut = StaminaFactory.Create(10f, 0.08f);
            sut.ConsumeStamina(4f);
            float before = sut.CurrentAbsolute;
            sut.ApplyModifiers(maxScale: 0.5f, regenScale: 1f);
            sut.ApplyModifiers(maxScale: 0.5f, regenScale: 1f);
            Assert.AreEqual(Mathf.Min(before, sut.Max), sut.CurrentAbsolute, 0.001f);
        }

        [Test]
        public void ExertionPenalty_IsOneWhenEmpty()
        {
            IStamina sut = StaminaFactory.Create(10f);
            sut.ConsumeStamina(10f);
            Assert.AreEqual(1f, sut.ExertionPenalty, 0.001f);
        }

        [Test]
        [TestCase(false, false, false, 1f)]
        [TestCase(false, false, true, StaminaPosture.StillRegenScale)]
        [TestCase(true, false, false, StaminaPosture.DownedRegenScale)]
        [TestCase(true, false, true, StaminaPosture.DownedRegenScale)]
        [TestCase(false, true, true, 1f)]
        [TestCase(true, true, true, 1f)]
        public void PostureRegenScale(bool downed, bool timedKnockdown, bool still, float expected)
        {
            Assert.AreEqual(expected, StaminaPosture.RegenScale(downed, timedKnockdown, still), 1e-6f);
        }

        [Test]
        public void DownedRegainsFastestThenStillThenMoving()
        {
            float moving = RegainedOverOneSecond(StaminaPosture.RegenScale(false, false, false));
            float still = RegainedOverOneSecond(StaminaPosture.RegenScale(false, false, true));
            float downed = RegainedOverOneSecond(StaminaPosture.RegenScale(true, false, false));
            float knockedDown = RegainedOverOneSecond(StaminaPosture.RegenScale(false, true, true));

            Assert.Greater(still, moving);
            Assert.Greater(downed, still);
            Assert.AreEqual(moving, knockedDown, 1e-6f);
        }

        [Test]
        public void StillnessTrackerStartsMovingAndSettlesWhenStill()
        {
            var tracker = new StillnessTracker();
            Vector3 position = new(3f, 0f, 4f);

            tracker.Sample(position, 0.02f);
            Assert.IsFalse(tracker.IsStill, "no window yet");

            Feed(tracker, position, Vector3.zero, StaminaPosture.StillnessWindow + 0.05f);
            Assert.IsTrue(tracker.IsStill);
        }

        [Test]
        public void StillnessTrackerSeesWalkingAndIgnoresVerticalDrift()
        {
            var tracker = new StillnessTracker();
            Vector3 position = Vector3.zero;
            tracker.Sample(position, 0.02f);

            position = Feed(tracker, position, new Vector3(1f, 0f, 0f), StaminaPosture.StillnessWindow + 0.05f);
            Assert.IsFalse(tracker.IsStill, "walking at 1 m/s");

            // Two windows: the first still holds the tail of the walk.
            Feed(tracker, position, new Vector3(0f, 1f, 0f), 2f * StaminaPosture.StillnessWindow + 0.05f);
            Assert.IsTrue(tracker.IsStill, "vertical only");
        }

        [Test]
        public void StillnessTrackerCountsPacingBackAndForth()
        {
            var tracker = new StillnessTracker();
            Vector3 position = Vector3.zero;
            tracker.Sample(position, 0.02f);

            for (int i = 0; i < 30; i++)
            {
                position.x = i % 2 == 0 ? 0.02f : 0f;
                tracker.Sample(position, 0.02f);
            }

            Assert.IsFalse(tracker.IsStill);
        }

        private static float RegainedOverOneSecond(float regenScale)
        {
            IStamina sut = StaminaFactory.Create(10f, 0.1f);
            sut.ConsumeStamina(10f);
            sut.ApplyModifiers(1f, regenScale);
            sut.RechargeStamina(1f);
            return sut.CurrentAbsolute;
        }

        private static Vector3 Feed(StillnessTracker tracker, Vector3 position, Vector3 velocity, float seconds)
        {
            const float step = 0.02f;
            for (float t = 0f; t < seconds; t += step)
            {
                position += velocity * step;
                tracker.Sample(position, step);
            }

            return position;
        }
    }
}
