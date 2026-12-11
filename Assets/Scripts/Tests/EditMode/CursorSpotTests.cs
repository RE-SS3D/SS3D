using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The spot under the cursor as a drop's aim and the head's look share it (<see cref="CursorSpot"/>): what a wall top
    /// reads as, and when the others are told (<see cref="CursorSpotSends"/>).
    /// </summary>
    public sealed class CursorSpotTests
    {
        private const float MaxHeight = HeadLookRules.MaxHeightAboveFeet;

        [Test]
        public void ReadPoint_KeepsAHitAtFaceHeight_AndReadsAWallTopOnTheFloor()
        {
            Ray down = new(new Vector3(0f, 6f, -6f), new Vector3(0f, -1f, 1f).normalized);

            Vector3 face = new(0f, 1.5f, 0f);
            Assert.AreEqual(face, CursorSpot.ReadPoint(down, face, 0f, MaxHeight), "a head or a wall face stays");

            Vector3 top = new(0f, 3f, -3f);
            Vector3 read = CursorSpot.ReadPoint(down, top, 0f, MaxHeight);
            Assert.AreEqual(0f, read.y, 1e-4f, "a wall top reads as the floor behind it");
            Assert.AreEqual(0f, read.z, 1e-3f);
        }

        [Test]
        public void ReadPoint_EachAimHasItsOwnHeight()
        {
            Ray down = new(new Vector3(0f, 6f, -6f), new Vector3(0f, -1f, 1f).normalized);
            Vector3 lockerTop = new(0f, 2f, -2f);
            Assert.AreEqual(lockerTop, CursorSpot.ReadPoint(down, lockerTop, 0f, 2.1f), "a drop reaches up to it");
            Assert.AreEqual(0f, CursorSpot.ReadPoint(down, lockerTop, 0f, 1.6f).y, 1e-4f, "a look reads the floor instead");
        }

        [Test]
        public void ReadPoint_FollowsTheBodysFeet_NotTheWorldOrigin()
        {
            Ray down = new(new Vector3(0f, 9f, -6f), new Vector3(0f, -1f, 1f).normalized);
            Vector3 read = CursorSpot.ReadPoint(down, new Vector3(0f, 6f, 0f), 3f, MaxHeight);
            Assert.AreEqual(3f, read.y, 1e-4f, "a body on an upper deck looks along its own floor");
        }

        [Test]
        public void ReadPoint_KeepsTheHit_WhenTheRayNeverReachesTheFloor()
        {
            Ray up = new(Vector3.zero, Vector3.up);
            Vector3 hit = new(0f, 5f, 0f);
            Assert.AreEqual(hit, CursorSpot.ReadPoint(up, hit, 0f, MaxHeight));
        }

        [Test]
        public void Sends_TheFirstAtOnce_ThenOnlyAfterTheIntervalAndAMove()
        {
            CursorSpotSends sends = default;
            Vector3 spot = new(2f, 0f, 3f);
            Assert.IsFalse(sends.HasSent);
            Assert.IsTrue(sends.TrySend(spot, 0f), "the first goes out at once");
            Assert.IsTrue(sends.HasSent);

            Assert.IsFalse(sends.TrySend(spot + Vector3.right, CursorSpotSends.Seconds * 0.5f), "too soon");
            float later = CursorSpotSends.Seconds * 2f;
            Assert.IsFalse(sends.TrySend(spot + (Vector3.right * (CursorSpotSends.Moved * 0.5f)), later), "not moved");
            Assert.IsTrue(sends.TrySend(spot + Vector3.right, later));
            Assert.IsFalse(sends.TrySend(spot + Vector3.right, later * 2f), "measured from the last one sent");
        }

        [Test]
        public void Sends_AfterAReset_TheNextIsAFirstOneAgain()
        {
            CursorSpotSends sends = default;
            sends.TrySend(Vector3.one, 5f);
            sends.Reset();
            Assert.IsFalse(sends.HasSent);
            Assert.IsTrue(sends.TrySend(Vector3.one, 5f), "the same spot at the same time, for a new aim");
        }
    }
}
