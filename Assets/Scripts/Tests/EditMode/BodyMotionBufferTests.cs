using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The motion stream (Documents/architecture/2026-12_body-network-state.md Phase 2, S3): samples are shown at the render
    /// tick, the aim turns the short way round, the input steps at its own tick, and an owner's ticks land on the server's.
    /// </summary>
    public class BodyMotionBufferTests
    {
        private static BodyMotionSample At(uint tick, float yaw, float velZ = 0f, ushort intent = 0) =>
            new() { Tick = tick, AimYaw = yaw, VelZ = velZ, Intent = intent };

        [Test]
        public void Sample_Interpolates_AndTurnsTheShortWay()
        {
            BodyMotionBuffer buffer = new();
            buffer.Add(At(10, 350f, 0f, 1));
            buffer.Add(At(12, 10f, 1f, 2));
            Assert.IsTrue(buffer.Sample(11, out BodyMotionSample middle));
            Assert.AreEqual(0f, UnityEngine.Mathf.DeltaAngle(0f, middle.AimYaw), 1e-3f, "through 0, not through 180");
            Assert.AreEqual(0.5f, middle.VelZ, 1e-5f);
            Assert.AreEqual(1, middle.Intent, "the input holds until the next sample's tick");
            Assert.IsTrue(buffer.Sample(12, out BodyMotionSample end));
            Assert.AreEqual(2, end.Intent);
        }

        [Test]
        public void Add_KeepsTickOrder_AndHoldsTheEnds()
        {
            BodyMotionBuffer buffer = new();
            buffer.Add(At(20, 20f));
            buffer.Add(At(10, 10f));
            Assert.IsFalse(buffer.Add(At(10, 99f)), "a tick already held");
            Assert.AreEqual(10u, buffer.OldestTick);
            Assert.AreEqual(20u, buffer.NewestTick);
            buffer.Sample(5, out BodyMotionSample before);
            buffer.Sample(25, out BodyMotionSample after);
            Assert.AreEqual((10f, 20f), (before.AimYaw, after.AimYaw));
        }

        [Test]
        public void OwnerTickOffset_TakesTheQuickestPacket_AndFollowsDrift()
        {
            OwnerTickOffset offset = new();
            Assert.AreEqual(105u, offset.ToServerTick(100, 105));
            Assert.AreEqual(106u, offset.ToServerTick(101, 109), "a slow packet keeps the quickest offset");
            for (uint i = 0; i < OwnerTickOffset.Window; i++)
            {
                offset.ToServerTick(200 + i, 210 + i);
            }

            Assert.AreEqual(226u, offset.ToServerTick(216, 226), "the owner drifted 5 ticks further behind");
        }
    }
}
