using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace EditorTests
{
    // Guards: the replicated movement input: direction and speed survive the two bytes closely, standing and "no one drives"
    // stay apart · Not cheaper because: pure encoding
    public class MovementIntentTests
    {
        [Test]
        public void WalkAndRunInputs_SurviveTheCode([Values(0f, 45f, 133f, 271f)] float heading, [Values(0.6f, 1.5f, 4f)] float speed)
        {
            Vector3 velocity = Quaternion.Euler(0f, heading, 0f) * Vector3.forward * speed;
            Assert.IsTrue(MovementIntentCode.TryDecode(MovementIntentCode.Encode(velocity), out Vector3 decoded));
            Assert.That(decoded.magnitude, Is.EqualTo(speed).Within(0.03f));
            Assert.That(Vector3.Angle(decoded, velocity), Is.LessThan(0.8f));
        }

        [Test]
        public void StandingStill_IsNotTheSameAsNoOne()
        {
            Assert.IsTrue(MovementIntentCode.TryDecode(MovementIntentCode.Encode(Vector3.zero), out Vector3 standing));
            Assert.AreEqual(Vector3.zero, standing);
            Assert.IsFalse(MovementIntentCode.TryDecode(MovementIntentCode.None, out _));
        }
    }
}
