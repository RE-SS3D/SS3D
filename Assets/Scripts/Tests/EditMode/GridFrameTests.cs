using FishNet.Serializing;
using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// A moving grid's frame (Documents/plans/shuttle-grids.plan.md, Phase 1): points go to it and back, what it carries keeps
    /// its place, its motion comes out of the poses held, and a body's samples don't blend from one grid to another.
    /// </summary>
    public class GridFrameTests
    {
        private static void AssertNear(Vector3 expected, Vector3 actual, float within = 1e-3f) =>
            Assert.Less(Vector3.Distance(expected, actual), within, $"expected {expected:F4}, was {actual:F4}");

        [Test]
        public void Frame_TakesPointsAndTurns_ThereAndBack()
        {
            GridFrame frame = new(new Vector3(100f, 0f, -50f), 73f);
            Vector3 world = new(103f, 1.5f, -44f);
            Quaternion turn = Quaternion.Euler(10f, 200f, 5f);
            AssertNear(world, frame.PointToWorld(frame.PointToLocal(world)));
            AssertNear(Vector3.right, frame.DirectionToWorld(frame.DirectionToLocal(Vector3.right)));
            Assert.Less(Quaternion.Angle(turn, frame.RotationToWorld(frame.RotationToLocal(turn))), 0.1f);
        }

        [Test]
        public void Shift_KeepsWhatIsAboard_AtItsPlaceOnTheDeck()
        {
            GridFrame from = new(new Vector3(5f, 0f, 5f), 350f);
            GridFrame to = new(new Vector3(6f, 0f, 4f), 20f);
            Vector3 local = new(3f, 0.5f, -2f);
            GridShift shift = new(from, to);
            AssertNear(to.PointToWorld(local), shift.Point(from.PointToWorld(local)));
            AssertNear(to.DirectionToWorld(Vector3.forward), shift.Direction(from.DirectionToWorld(Vector3.forward)));
        }

        [Test]
        public void Between_TurnsTheShortWay_AndSaysHowFastItMoves()
        {
            GridFrame middle = GridFrame.Between(new GridFrame(Vector3.zero, 350f), new GridFrame(new Vector3(1f, 0f, 0f), 10f), 0.5f, 0.1f);
            Assert.AreEqual(0f, Mathf.DeltaAngle(0f, middle.Yaw), 1e-3f);
            AssertNear(new Vector3(10f, 0f, 0f), middle.Velocity);
            Assert.AreEqual(200f, middle.YawRate, 1e-2f);
        }

        /// <summary>A jump to hyperspace shows no hull on the way, and gives nothing aboard its speed.</summary>
        [Test]
        public void Between_AJump_IsAtOneEndOrTheOther_AtRest()
        {
            GridFrame here = new(Vector3.zero, 90f);
            GridFrame there = new(new Vector3(270f, 0f, 0f), 90f);
            GridFrame before = GridFrame.Between(here, there, 0.9f, 0.1f);
            GridFrame after = GridFrame.Between(here, there, 1.5f, 0.1f);
            AssertNear(here.Position, before.Position);
            AssertNear(there.Position, after.Position);
            Assert.IsFalse(before.Moves || after.Moves);
        }

        [Test]
        public void VelocityAt_IsHowFarTheSpotMoves()
        {
            GridFrame frame = new(new Vector3(2f, 0f, 3f), 30f, new Vector3(4f, 0f, -1f), 45f);
            const float seconds = 0.001f;
            GridFrame later = new(frame.Position + (frame.Velocity * seconds), frame.Yaw + (frame.YawRate * seconds));
            Vector3 local = new(5f, 0f, -4f);
            Vector3 moved = (later.PointToWorld(local) - frame.PointToWorld(local)) / seconds;
            AssertNear(moved, frame.VelocityAt(frame.PointToWorld(local)), 0.02f);
        }

        /// <summary>A body stepped against a turning grid still flies straight in the world.</summary>
        [Test]
        public void DriftAcceleration_KeepsAFloatingBodyOnItsStraightLine()
        {
            const float step = 0.001f;
            GridFrame frame = new(Vector3.zero, 0f, new Vector3(3f, 0f, 0f), 30f);
            Vector3 position = new(5f, 0f, 2f);
            Vector3 straight = new(0f, 0f, 2f);
            Vector3 relative = straight - frame.VelocityAt(position);
            Vector3 expected = position + straight;
            for (int i = 0; i < 1000; i++)
            {
                GridFrame next = new(frame.Position + (frame.Velocity * step), frame.Yaw + (frame.YawRate * step), frame.Velocity, frame.YawRate);
                GridShift shift = new(frame, next);
                relative += frame.DriftAcceleration(position, relative) * step;
                position = shift.Point(position + (relative * step));
                relative = shift.Direction(relative);
                frame = next;
            }

            AssertNear(expected, position, 0.02f);
        }

        [Test]
        public void Track_ShowsBetweenPoses_WhateverOrderTheyCameIn()
        {
            GridTrack track = new();
            Assert.IsFalse(track.Sample(10, 0.1f, out _));
            track.Add(12, new GridFrame(new Vector3(2f, 0f, 0f), 0f));
            track.Add(10, new GridFrame(Vector3.zero, 0f));
            track.Add(11, new GridFrame(new Vector3(1.5f, 0f, 0f), 0f));
            track.Add(11, new GridFrame(new Vector3(9f, 0f, 0f), 0f));
            Assert.AreEqual(3, track.Count, "a tick already held is ignored");
            Assert.IsTrue(track.Sample(10.5, 0.1f, out GridFrame shown));
            AssertNear(new Vector3(0.75f, 0f, 0f), shown.Position);
            AssertNear(new Vector3(15f, 0f, 0f), shown.Velocity);
            Assert.IsTrue(track.Sample(13, 0.1f, out GridFrame ahead));
            AssertNear(new Vector3(2.5f, 0f, 0f), ahead.Position);
            Assert.IsTrue(track.Sample(30, 0.1f, out GridFrame last));
            AssertNear(new Vector3(2f + (0.5f * GridTrack.MaxAheadTicks), 0f, 0f), last.Position);
        }

        [Test]
        public void Track_ForgetsTheOldest_WhenFull()
        {
            GridTrack track = new();
            for (uint tick = 1; tick <= GridTrack.Capacity + 5; tick++)
            {
                track.Add(tick, new GridFrame(new Vector3(tick, 0f, 0f), 0f));
            }

            track.Add(2, default);
            Assert.AreEqual(GridTrack.Capacity, track.Count);
            Assert.AreEqual(6u, track.OldestTick);
            Assert.AreEqual(GridTrack.Capacity + 5u, track.NewestTick);
        }

        /// <summary>At 60 frames a second and poses that come in pairs, the hull's speed stays within 3%.</summary>
        [Test]
        public void Clock_RunsEvenly_ThoughPosesComeInBursts()
        {
            GridClock clock = new(2f);
            float slowest = 1f;
            float fastest = 1f;
            for (int frame = 0; frame < 1200; frame++)
            {
                uint newest = 100u + (uint)(frame / 4 * 2);
                double before = clock.Tick;
                clock.Advance(1f / 60f, 30f, newest, false);
                Assert.LessOrEqual(clock.Tick, newest + GridTrack.MaxAheadTicks);
                if (frame > 300)
                {
                    float speed = (float)(clock.Tick - before) / 0.5f;
                    slowest = Mathf.Min(slowest, speed);
                    fastest = Mathf.Max(fastest, speed);
                }
            }

            Assert.Greater(slowest, 0.97f);
            Assert.Less(fastest, 1.03f);
        }

        /// <summary>
        /// What a client at 60 frames a second draws of a hull at 10 m/s and 30°/s, its poses five at a time (a server at 6
        /// frames a second): no frame moves it more than a centimetre from where its last one was taking it.
        /// </summary>
        [Test]
        public void Hull_FliesSmoothly_OnPosesInBurstsOfFive()
        {
            const float radius = 19.1f;
            GridClock clock = new(2f);
            GridTrack track = new();
            GridFrame last = default;
            Vector3 lastStep = Vector3.zero;
            float worst = 0f;
            uint tick = 100;
            for (int frame = 0; frame < 1200; frame++)
            {
                for (int i = 0; frame % 10 == 0 && i < 5; i++)
                {
                    float angle = ++tick / 30f * 30f * Mathf.Deg2Rad;
                    track.Add(tick, new GridFrame(new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius, -angle * Mathf.Rad2Deg));
                }

                clock.Advance(1f / 60f, 30f, track.NewestTick, false);
                track.Sample(clock.Tick, 1f / 30f, out GridFrame shown);
                Vector3 step = shown.Position - last.Position;
                if (frame > 300)
                {
                    worst = Mathf.Max(worst, Vector3.Distance(step, lastStep));
                }

                (last, lastStep) = (shown, step);
            }

            Assert.Less(worst, 0.01f);
        }

        [Test]
        public void Motion_HoldsAcrossAGridChange_AndSurvivesTheWire()
        {
            BodyMotionSample aboard = new() { Tick = 10, Grid = 7, RootPosition = Vector3.one, RootRotation = Quaternion.identity };
            BodyMotionSample ashore = new() { Tick = 12, RootPosition = Vector3.one * 1.1f, RootRotation = Quaternion.identity };
            BodyMotionSample middle = BodyMotionSample.Lerp(aboard, ashore, 0.9f);
            Assert.AreEqual(7, middle.Grid);
            AssertNear(Vector3.one, middle.RootPosition);
            Assert.AreEqual(0, BodyMotionSample.Lerp(aboard, ashore, 1f).Grid);
            Assert.IsTrue(aboard.Differs(new BodyMotionSample { RootPosition = Vector3.one, RootRotation = Quaternion.identity }));

            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteBodyMotionSample(aboard);
            PooledReader reader = ReaderPool.Retrieve(writer.GetArraySegment(), null);
            Assert.AreEqual(7, reader.ReadBodyMotionSample().Grid);
            writer.Store();
            reader.Store();
        }

        [Test]
        public void IntentCode_TurnsWithTheGrid()
        {
            ushort north = MovementIntentCode.Encode(Vector3.forward * 2f);
            Assert.IsTrue(MovementIntentCode.TryDecode(MovementIntentCode.Turn(north, 90f), out Vector3 east));
            AssertNear(Vector3.right * 2f, east, 0.05f);
            Assert.AreEqual(north, MovementIntentCode.Turn(MovementIntentCode.Turn(north, 90f), -90f));
            Assert.AreEqual(MovementIntentCode.None, MovementIntentCode.Turn(MovementIntentCode.None, 45f));
        }
    }
}
