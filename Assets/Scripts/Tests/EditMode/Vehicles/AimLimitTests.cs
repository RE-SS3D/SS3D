using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Tests.EditMode.Vehicles
{
    /// <summary>How far round a sitter aims (combat.md §3, <see cref="AimArc"/>, <see cref="AimLimit"/>).</summary>
    public sealed class AimLimitTests
    {
        private static readonly Vector3 Pivot = new(3f, 0f, -2f);
        private static readonly AimArc Arc = new() { GunSide = 100f, Across = 70f, BothHands = 55f };

        [Test]
        public void ABodyWithoutALimitAimsAllRound()
        {
            Vector3 behind = new(0f, 1f, -5f);
            Assert.AreEqual(behind, default(AimLimit).Clamp(behind));
        }

        [TestCase(AimingHands.RightHand, 90f, 90f)]
        [TestCase(AimingHands.RightHand, 150f, 100f)]
        [TestCase(AimingHands.RightHand, -150f, -70f)]
        [TestCase(AimingHands.LeftHand, 150f, 70f)]
        [TestCase(AimingHands.LeftHand, -150f, -100f)]
        [TestCase(AimingHands.GunInEach, 150f, 70f)]
        [TestCase(AimingHands.BothHands, -90f, -55f)]
        public void AnAimPastTheEdgeStopsAtTheEdge(AimingHands hold, float aimed, float expected)
        {
            const float facing = 200f;
            Vector3 limited = Arc.For(Pivot, facing, hold).Clamp(At(facing + aimed, 4f, 1.2f));
            Assert.Less(Vector3.Distance(At(facing + expected, 4f, 1.2f), limited), 0.001f, "same distance and height, at the edge");
        }

        [Test]
        public void TheAimComesRoundTheFront()
        {
            AimLimit limit = Arc.For(Pivot, 0f, AimingHands.RightHand);
            Vector3 aim = At(170f, 4f, 1f);
            Vector3 other = At(-170f, 4f, 1f);
            float last = 100f;
            for (int i = 0; i < 60; i++)
            {
                aim = limit.Ease(aim, other, 0.2f, 10f);
                float yaw = Vector3.SignedAngle(Vector3.forward, aim - new Vector3(Pivot.x, aim.y, Pivot.z), Vector3.up);
                Assert.That(yaw, Is.InRange(-70.1f, 100.1f));
                Assert.That(last - yaw, Is.InRange(-0.01f, 10.01f), "always onward, never faster than asked");
                last = yaw;
            }

            Assert.AreEqual(-70f, last, 0.5f);
        }

        private static Vector3 At(float yaw, float distance, float height) =>
            Pivot + (Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * distance) + (Vector3.up * height);
    }
}
