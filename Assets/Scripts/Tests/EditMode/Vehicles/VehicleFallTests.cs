using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Driving;
using UnityEngine;

namespace SS3D.Tests.EditMode.Vehicles
{
    // Guards: a rider knocked off falls beside or behind the vehicle, whichever way they were pushed (VehicleFall; cleaning.md §4a)
    public sealed class VehicleFallTests
    {
        private static readonly Vector3 Ahead = Vector3.forward;

        [TestCase(0f, 1f)]
        [TestCase(0.01f, 1f)]
        [TestCase(1f, 1f)]
        [TestCase(-1f, 1f)]
        [TestCase(1f, 0f)]
        public void APushTowardTheVehicle_GoesOffItsSide(float x, float z)
        {
            Vector3 off = VehicleFall.Off(new Vector3(x, 0.3f, z), Ahead);

            Assert.Less(Vector3.Dot(off, Ahead), -0.3f, "backward");
            Assert.Greater(Mathf.Abs(off.x), 0.8f, "and mostly sideways");
            Assert.AreEqual(0f, off.y, 1e-4f);
            if (Mathf.Abs(x) > 0.1f)
            {
                Assert.AreEqual(Mathf.Sign(x), Mathf.Sign(off.x), "to the side it was pushed to");
            }
        }

        [Test]
        public void APushAwayFromIt_StaysAsItIs()
        {
            Vector3 push = new Vector3(0.2f, -0.1f, -1f).normalized;

            Assert.AreEqual(push, VehicleFall.Off(push, Ahead));
        }

        [Test]
        public void NoPush_FallsBackward() => Assert.AreEqual(-Ahead, VehicleFall.Off(null, Ahead));
    }
}
