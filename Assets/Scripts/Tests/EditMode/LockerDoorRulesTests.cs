using NUnit.Framework;
using SS3D.Systems.Furniture;
using UnityEngine;

namespace EditorTests
{
    public sealed class LockerDoorRulesTests
    {
        private const float Frame = 1f / 60f;

        [Test]
        public void Opening_IsQuick_OvershootsAndSettles()
        {
            float angle = 0f;
            float speed = LockerDoorRules.OpeningSpeed;
            float reachedAt = -1f;
            float highest = 0f;
            float seconds = 0f;
            while (!LockerDoorRules.IsSettled(true, angle, speed) && seconds < 5f)
            {
                LockerDoorRules.Swing(true, ref angle, ref speed, Frame);
                seconds += Frame;
                highest = Mathf.Max(highest, angle);
                if (reachedAt < 0f && angle >= LockerDoorRules.OpenAngle)
                {
                    reachedAt = seconds;
                }
            }

            Assert.That(reachedAt, Is.InRange(0.05f, 0.35f), "The door flies open");
            Assert.That(highest, Is.GreaterThan(LockerDoorRules.OpenAngle + 2f), "and swings past, so it wiggles");
            Assert.That(highest, Is.LessThanOrEqualTo(LockerDoorRules.MaxAngle));
            Assert.That(seconds, Is.InRange(0.5f, 3f), "before it stands still");
        }

        [Test]
        public void Shutting_HitsTheFrame_AndNeverGoesThroughIt()
        {
            float angle = LockerDoorRules.OpenAngle;
            float speed = 0f;
            bool slammed = false;
            for (int i = 0; i < 240; i++)
            {
                slammed |= LockerDoorRules.Swing(false, ref angle, ref speed, Frame) > 0f;
                Assert.That(angle, Is.GreaterThanOrEqualTo(0f));
            }

            Assert.IsTrue(slammed, "It slams");
            Assert.IsTrue(LockerDoorRules.IsSettled(false, angle, speed), "and stays shut");
        }

        [Test]
        public void SlowFrames_DoNotThrowTheDoorOff()
        {
            float angle = 0f;
            float speed = LockerDoorRules.OpeningSpeed;
            for (int i = 0; i < 100; i++)
            {
                LockerDoorRules.Swing(true, ref angle, ref speed, 0.25f);
                Assert.That(angle, Is.InRange(0f, LockerDoorRules.MaxAngle));
            }

            Assert.That(angle, Is.EqualTo(LockerDoorRules.OpenAngle).Within(1f));
        }

        [TestCase(-1f, 0f, 0f)]
        [TestCase(0f, 1f, 90f)]
        [TestCase(1f, 0f, 180f)]
        public void Bearing_IsTheAngleOfADoorPointingAtTheBody(float x, float z, float degrees) =>
            Assert.That(LockerDoorRules.Bearing(new Vector3(x, 0f, z)), Is.EqualTo(degrees).Within(0.01f));

        [Test]
        public void Clearance_GrowsAsTheBodyNears_AndIsNoneOutOfReach()
        {
            Assert.IsFalse(LockerDoorRules.TryGetClearance(0.8f, 0.25f, 0.5f, out _), "The door swings clear of a body further off");
            Assert.IsTrue(LockerDoorRules.TryGetClearance(0.7f, 0.25f, 0.5f, out float far));
            Assert.IsTrue(LockerDoorRules.TryGetClearance(0.4f, 0.25f, 0.5f, out float near));
            Assert.That(near, Is.GreaterThan(far));
            Assert.That(far, Is.GreaterThan(0f));
        }
    }
}
