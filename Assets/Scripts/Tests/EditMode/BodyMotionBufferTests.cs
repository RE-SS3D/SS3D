using FishNet.Serializing;
using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The motion stream (Documents/architecture/systems/body-network.md Phase 2, S3 and S4): samples are shown at the
    /// render tick, the aim turns the short way round, the input steps at its own tick, a root that was put somewhere jumps
    /// there, and an owner's ticks land on the server's.
    /// </summary>
    public class BodyMotionBufferTests
    {
        private static BodyMotionSample At(uint tick, float yaw, float velZ = 0f, ushort intent = 0) =>
            new() { Tick = tick, AimYaw = yaw, VelZ = velZ, Intent = intent, RootRotation = Quaternion.identity };

        private static BodyMotionSample Root(uint tick, Vector3 position, float yaw) =>
            new() { Tick = tick, RootPosition = position, RootRotation = Quaternion.Euler(0f, yaw, 0f) };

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
        public void Sample_MovesTheRootBetweenSamples_ButJumpsAPlacedOne()
        {
            BodyMotionBuffer buffer = new();
            buffer.Add(Root(10, Vector3.zero, 0f));
            buffer.Add(Root(12, new Vector3(0.2f, 0f, 0f), 90f));
            buffer.Add(Root(14, new Vector3(5f, 0f, 0f), 90f));
            Assert.IsTrue(buffer.Sample(11, out BodyMotionSample walked));
            Assert.AreEqual(0.1f, walked.RootPosition.x, 1e-5f);
            Assert.AreEqual(45f, walked.RootRotation.eulerAngles.y, 1e-2f);
            Assert.IsTrue(buffer.Sample(13.5, out BodyMotionSample placed));
            Assert.AreEqual(0.2f, placed.RootPosition.x, 1e-5f, "further than TeleportMetres: held, not slid");
            Assert.IsTrue(buffer.Sample(14, out BodyMotionSample arrived));
            Assert.AreEqual(5f, arrived.RootPosition.x, 1e-5f);
        }

        [Test]
        public void Differs_SeesTheRootMove()
        {
            BodyMotionSample still = Root(10, Vector3.zero, 0f);
            Assert.IsFalse(still.Differs(Root(11, Vector3.zero, 0f)));
            Assert.IsTrue(still.Differs(Root(11, new Vector3(0f, 0f, 0.01f), 0f)));
            Assert.IsTrue(still.Differs(Root(11, Vector3.zero, 1f)));
        }

        [Test]
        public void Sample_SurvivesTheWire()
        {
            BodyMotionSample sent = new()
            {
                Tick = 123456, RootPosition = new Vector3(1.5f, 0.25f, -7f), RootRotation = Quaternion.Euler(0f, 135f, 0f),
                AimYaw = 120f, AimPitch = -12f, VelX = 0.3f, VelZ = -1f, Intent = 4321,
            };

            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteBodyMotionSample(sent);
            Reader reader = new(writer.GetArraySegment(), null);
            BodyMotionSample received = reader.ReadBodyMotionSample();
            int length = writer.Length;
            writer.Store();

            Assert.AreEqual(sent.Tick, received.Tick);
            Assert.AreEqual(sent.RootPosition, received.RootPosition);
            Assert.Less(Quaternion.Angle(sent.RootRotation, received.RootRotation), 0.2f);
            Assert.AreEqual((sent.AimYaw, sent.AimPitch, sent.VelX, sent.VelZ, sent.Intent),
                (received.AimYaw, received.AimPitch, received.VelX, received.VelZ, received.Intent));
            Assert.LessOrEqual(length, 39, "the rotation packs to 4 bytes, and no grid to 1");
        }

        [Test]
        public void Add_KeepsTickOrder_AndHoldsTheEnds()
        {
            BodyMotionBuffer buffer = new();
            buffer.Add(At(20, 20f));
            buffer.Add(At(10, 10f));
            Assert.IsTrue(buffer.Add(At(10, 15f)), "a tick already held: the later one wins");
            Assert.AreEqual(10u, buffer.OldestTick);
            Assert.AreEqual(20u, buffer.NewestTick);
            buffer.Sample(5, out BodyMotionSample before);
            buffer.Sample(25, out BodyMotionSample after);
            Assert.AreEqual((15f, 20f), (before.AimYaw, after.AimYaw));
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

        [Test]
        public void OwnerTickOffset_HoldsAForgedTick_ToTheServersPlusTheLead()
        {
            const uint server = 1000;
            OwnerTickOffset offset = new();
            Assert.AreEqual(server, offset.ToServerTick(server + 30, server), "a tick 30 ahead sets the offset to -30");
            Assert.AreEqual(0u, offset.ToServerTick(0, server), "then one at 0 maps to -30: held at 0, not wrapped to near 2^32");
            Assert.IsTrue(offset.TryMap(1_000_000, server, out uint oneShot));
            Assert.AreEqual(server + OwnerTickOffset.MaxLeadTicks, oneShot, "a one-shot stamped 10^6 ahead stops at the allowed lead");
            Assert.IsFalse(new OwnerTickOffset().TryMap(1_000_000, server, out uint unlearned));
            Assert.AreEqual(server + OwnerTickOffset.MaxLeadTicks, unlearned, "before any offset is learned too");
        }

        [Test]
        public void ASample_TheShrinkingOffsetPutsOnAHeldTick_ReplacesIt()
        {
            OwnerTickOffset offset = new();
            BodyMotionBuffer buffer = new();
            buffer.Add(At(offset.ToServerTick(100, 110), 10f));
            buffer.Add(At(offset.ToServerTick(101, 110), 0f));
            Assert.AreEqual(1, buffer.Count, "a quicker packet: both on 110");
            buffer.Sample(110, out BodyMotionSample shown);
            Assert.AreEqual(0f, shown.AimYaw, "the owner's last word, not dropped until the next keyframe");
        }
    }
}
