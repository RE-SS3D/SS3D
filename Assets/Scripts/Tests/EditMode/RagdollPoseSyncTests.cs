using System.Linq;
using FishNet.Component.Transforming;
using FishNet.Serializing;
using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The ragdoll pose snapshot (Documents/architecture/2026-12_body-network-state.md Phase 1): its wire format, the receive
    /// buffer and render clock, the bone order, and Human.prefab's wiring.
    /// </summary>
    public class RagdollPoseSyncTests
    {
        private const string HumanPrefabPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";
        private const int Bones = 3;
        private const float TickRate = 30f;

        /// <summary>The body's render clock following <paramref name="buffer"/> alone, as BodyTimeline runs it while only the pose streams.</summary>
        private static BodyRenderClock Clock(RagdollPoseBuffer buffer)
        {
            BodyRenderClock clock = new();
            clock.Add(buffer);
            return clock;
        }

        private static RagdollPoseSnapshot Pose(uint tick, float x, byte collapse = 1, float degrees = 0f)
        {
            RagdollPoseSnapshot pose = RagdollPoseSnapshot.WithBones(Bones);
            pose.Tick = tick;
            pose.Collapse = collapse;
            pose.RootPosition = new Vector3(x, 0f, 0f);
            pose.RootRotation = Quaternion.identity;
            pose.HipsLocalPosition = new Vector3(0f, 1f, x);
            for (int i = 0; i < Bones; i++)
            {
                pose.BoneRotations[i] = Quaternion.Euler(0f, degrees, 0f);
            }

            return pose;
        }

        [Test]
        public void Snapshot_SurvivesTheWire()
        {
            RagdollPoseSnapshot sent = Pose(123456, 2.5f, 7, 40f);
            sent.RootRotation = Quaternion.Euler(0f, 90f, 0f);
            PooledWriter writer = WriterPool.GetWriter();
            writer.WriteRagdollPoseSnapshot(sent);
            Reader reader = new(writer.GetArraySegment(), null);
            RagdollPoseSnapshot received = reader.ReadRagdollPoseSnapshot();
            int length = writer.Length;
            writer.Store();

            Assert.AreEqual(sent.Tick, received.Tick);
            Assert.AreEqual(sent.Collapse, received.Collapse);
            Assert.AreEqual(sent.RootPosition, received.RootPosition);
            Assert.AreEqual(sent.HipsLocalPosition, received.HipsLocalPosition);
            Assert.Less(Quaternion.Angle(sent.RootRotation, received.RootRotation), 0.2f);
            Assert.AreEqual(Bones, received.BoneCount);
            for (int i = 0; i < Bones; i++)
            {
                Assert.Less(Quaternion.Angle(sent.BoneRotations[i], received.BoneRotations[i]), 0.2f, $"bone {i}");
            }

            Assert.LessOrEqual(length, 4 + 1 + 12 + 4 + 12 + 1 + Bones * 4, "rotations pack to 4 bytes");
        }

        [Test]
        public void Buffer_ShowsTheBodyDelayTicksBehindTheNewest_Interpolated()
        {
            RagdollPoseBuffer buffer = new(Bones);
            BodyRenderClock clock = Clock(buffer);
            for (uint tick = 100; tick <= 110; tick++)
            {
                buffer.Add(Pose(tick, tick));
            }

            Assert.IsTrue(clock.Advance(0f, TickRate));
            // A new timeline starts at most StartLagTicks behind where it should be, and catches up.
            Assert.AreEqual(110 - BodyRenderClock.DelayTicks - BodyRenderClock.StartLagTicks, clock.RenderTick, 1e-6);
            // 60 fps, one packet every other frame: NewestTick steps, so measure the lag averaged over the last second.
            double lagSum = 0;
            for (int frame = 0; frame < 180; frame++)
            {
                clock.Advance(0f, TickRate);
                buffer.Add(Pose((uint)(111 + frame / 2), 111 + frame / 2));
                if (frame >= 120)
                {
                    // Where the clock measures its error: before this frame's step.
                    lagSum += buffer.NewestTick - clock.RenderTick;
                }

                clock.Advance(1f / 60f, TickRate);
            }

            Assert.AreEqual(BodyRenderClock.DelayTicks, lagSum / 60, 0.25, "settles DelayTicks behind the newest on average");

            RagdollPoseSnapshot shown = RagdollPoseSnapshot.WithBones(Bones);
            Assert.IsTrue(buffer.Sample(195.25, ref shown));
            Assert.AreEqual(195.25f, shown.RootPosition.x, 1e-4f, "root interpolated between the ticks either side");
            Assert.AreEqual(195.25f, shown.HipsLocalPosition.z, 1e-4f, "hips from the same tick as the root");
        }

        [Test]
        public void Buffer_KeepsTickOrder_AndTheLaterOfOneTick()
        {
            RagdollPoseBuffer buffer = new(Bones);
            Assert.IsTrue(buffer.Add(Pose(10, 10)));
            Assert.IsTrue(buffer.Add(Pose(12, 12)));
            Assert.IsTrue(buffer.Add(Pose(11, 99)), "a late packet still fills its gap");
            Assert.IsTrue(buffer.Add(Pose(11, 11)), "a tick already held: the later one replaces it");
            RagdollPoseSnapshot shown = RagdollPoseSnapshot.WithBones(Bones);
            buffer.Sample(11, ref shown);
            Assert.AreEqual(11f, shown.RootPosition.x);
            Assert.AreEqual(10u, buffer.OldestTick);
            Assert.AreEqual(12u, buffer.NewestTick);
        }

        [Test]
        public void Buffer_Full_DropsTheOldest()
        {
            RagdollPoseBuffer buffer = new(Bones);
            for (uint tick = 1; tick <= RagdollPoseBuffer.Capacity + 5; tick++)
            {
                buffer.Add(Pose(tick, tick));
            }

            Assert.AreEqual(RagdollPoseBuffer.Capacity, buffer.Count);
            Assert.AreEqual(6u, buffer.OldestTick);
            Assert.IsFalse(buffer.Add(Pose(2, 2)), "older than everything held");
            RagdollPoseSnapshot shown = RagdollPoseSnapshot.WithBones(Bones);
            for (uint tick = 6; tick <= RagdollPoseBuffer.Capacity + 5; tick++)
            {
                buffer.Sample(tick, ref shown);
                Assert.AreEqual((float)tick, shown.RootPosition.x, $"slot for tick {tick} kept its own arrays");
                Assert.AreEqual((float)tick, shown.HipsLocalPosition.z);
            }
        }

        [Test]
        public void Buffer_HoldsTheNewest_InsteadOfGuessingAhead()
        {
            RagdollPoseBuffer buffer = new(Bones);
            BodyRenderClock clock = Clock(buffer);
            buffer.Add(Pose(1, 1));
            buffer.Add(Pose(2, 2));
            for (int frame = 0; frame < 30; frame++)
            {
                clock.Advance(1f / 60f, TickRate);
            }

            Assert.AreEqual(2.0, clock.RenderTick, 1e-6);
        }

        [Test]
        public void Buffer_ClosedCollapse_IgnoresItsLatePackets_ButTheNextCollapseStartsFresh()
        {
            RagdollPoseBuffer buffer = new(Bones);
            buffer.Add(Pose(10, 10, collapse: 3));
            buffer.Add(Pose(11, 11, collapse: 3));
            buffer.Close();
            Assert.AreEqual(0, buffer.Count);
            Assert.IsFalse(buffer.Add(Pose(12, 12, collapse: 3)), "late packet from the closed collapse");
            Assert.IsTrue(buffer.Add(Pose(500, 5, collapse: 4)));
            Assert.AreEqual(1, buffer.Count);
        }

        [Test]
        public void Buffer_AfterAnOwnerChange_TheNewOwnersFirstCollapseShows_EvenWithTheClosedNumber()
        {
            // A reconnected owner counts its collapses from the start again, so its first fall reuses the number closed last.
            RagdollPoseBuffer buffer = new(Bones);
            buffer.Add(Pose(10, 10, collapse: 1));
            buffer.Close();
            buffer.ForgetClosed();

            Assert.IsTrue(buffer.Add(Pose(900, 9, collapse: 1)), "the new owner's first collapse");
            Assert.AreEqual(1, buffer.Count, "and it is held to show");
        }

        [Test]
        public void RelayGuard_PassesAnHonestOwner_TwoPosesEveryTick()
        {
            PoseRelayGuard guard = new();
            for (uint tick = 100; tick < 400; tick++)
            {
                Assert.IsTrue(guard.Accept(tick, tick - 1), $"held-back pose at {tick}");
                Assert.IsTrue(guard.Accept(tick, tick + 3), $"current pose at {tick}");
            }
        }

        [Test]
        public void RelayGuard_PassesABurst_ThenHoldsAFloodToItsRate()
        {
            PoseRelayGuard guard = new();
            int accepted = 0;
            for (int i = 0; i < 100; i++)
            {
                accepted += guard.Accept(100, 100) ? 1 : 0;
            }

            Assert.AreEqual(PoseRelayGuard.Burst, accepted, "one tick's flood");
            Assert.IsTrue(guard.Accept(101, 101));
            Assert.IsTrue(guard.Accept(101, 101));
            Assert.IsFalse(guard.Accept(101, 101), "the next tick refills two");
        }

        [Test]
        public void RelayGuard_DropsAFarFutureTick()
        {
            PoseRelayGuard guard = new();
            Assert.IsTrue(guard.Accept(1000, 1000 + PoseRelayGuard.MaxLeadTicks));
            Assert.IsFalse(guard.Accept(1000, 1001 + PoseRelayGuard.MaxLeadTicks));
            Assert.IsFalse(guard.Accept(1000, uint.MaxValue));
        }

        [Test]
        public void Buffer_NewCollapseWithoutClose_StartsANewTimeline()
        {
            RagdollPoseBuffer buffer = new(Bones);
            BodyRenderClock clock = Clock(buffer);
            buffer.Add(Pose(10, 10, collapse: 1));
            buffer.Add(Pose(11, 11, collapse: 1));
            clock.Advance(0f, TickRate);
            buffer.Add(Pose(40, 40, collapse: 0x81));
            Assert.AreEqual(1, buffer.Count, "the server took the body over");
            clock.Advance(0f, TickRate);
            Assert.AreEqual(40.0, clock.RenderTick, 1e-6);
        }

        [Test]
        public void Buffer_ClockFarBehind_Jumps()
        {
            RagdollPoseBuffer buffer = new(Bones);
            BodyRenderClock clock = Clock(buffer);
            buffer.Add(Pose(10, 10));
            clock.Advance(0f, TickRate);
            buffer.Add(Pose(60, 60));
            clock.Advance(0f, TickRate);
            Assert.AreEqual(60 - BodyRenderClock.DelayTicks, clock.RenderTick, 1e-6);
        }

        [Test]
        public void Buffer_WrongRig_IsIgnored()
        {
            RagdollPoseBuffer buffer = new(Bones);
            RagdollPoseSnapshot other = RagdollPoseSnapshot.WithBones(Bones + 1);
            other.Collapse = 1;
            Assert.IsFalse(buffer.Add(other));
        }

        [Test]
        public void Differs_OnlyPastTheThresholds()
        {
            RagdollPoseSnapshot a = Pose(1, 0f);
            Assert.IsFalse(a.Differs(Pose(2, 0.0005f)));
            Assert.IsTrue(a.Differs(Pose(2, 0.002f)));
            Assert.IsFalse(a.Differs(Pose(2, 0f, degrees: 0.1f)));
            Assert.IsTrue(a.Differs(Pose(2, 0f, degrees: 1f)));
        }

        [Test]
        public void Rig_TakesThePartsAndTheBonesBetweenThem_ParentsFirst()
        {
            GameObject hips = new("hips");
            try
            {
                Transform spine = new GameObject("spine").transform;
                spine.SetParent(hips.transform);
                Transform chest = new GameObject("chest").transform;
                chest.SetParent(spine);
                Transform head = new GameObject("head").transform;
                head.SetParent(chest);
                Transform thigh = new GameObject("thigh").transform;
                thigh.SetParent(hips.transform);
                new GameObject("tail").transform.SetParent(hips.transform);

                Transform[] bones = RagdollPoseRig.Bones(hips.transform, new[] { head, thigh, hips.transform, spine });
                CollectionAssert.AreEqual(new[] { "hips", "spine", "chest", "head", "thigh" }, bones.Select(b => b.name).ToArray());
            }
            finally
            {
                Object.DestroyImmediate(hips);
            }
        }

        [Test]
        public void HumanPrefab_SendsItsRagdollAsOneSnapshot_NotABoneNetworkTransformEach()
        {
            GameObject human = AssetDatabase.LoadAssetAtPath<GameObject>(HumanPrefabPath);
            Assert.IsNotNull(human);
            Assert.IsNotNull(human.GetComponent<BodyTimeline>(), "run SS3D/Entities/Run All Human Prefab Recipes");
            RagdollPart[] parts = human.GetComponentsInChildren<RagdollPart>(true);
            Assert.AreEqual(13, parts.Length);
            string[] synced = parts.Where(part => part.GetComponent<NetworkTransform>() != null).Select(part => part.name).ToArray();
            CollectionAssert.IsEmpty(synced, "bone NetworkTransforms left; run SS3D/Entities/Run All Human Prefab Recipes");
            Assert.IsNull(human.GetComponent<NetworkTransform>(), "the root goes in the motion stream (Phase 2, S4)");

            Transform hips = parts.Single(part => part.name == "hips").transform;
            Transform[] bones = RagdollPoseRig.Bones(hips, parts.Select(part => part.transform));
            CollectionAssert.AreEqual(
                new[] { "hips", "spine", "chest", "neck", "head", "shoulder_l", "upper_arm_l", "forearm_l", "shoulder_r",
                    "upper_arm_r", "forearm_r", "thigh_l", "lower_leg_l", "thigh_r", "lower_leg_r" }.OrderBy(n => n),
                bones.Select(bone => bone.name).OrderBy(n => n),
                "the snapshot carries every ragdoll part and the chest and neck between them");
        }
    }
}
