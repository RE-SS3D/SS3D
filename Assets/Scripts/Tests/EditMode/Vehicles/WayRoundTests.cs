using NUnit.Framework;
using SS3D.Systems.Vehicles;
using UnityEngine;

namespace SS3D.Tests.EditMode.Vehicles
{
    /// <summary>
    /// The janicart meets an airlock's opening (0.81 m) off its middle or at an angle (cleaning.md §4a, <see cref="WayRound"/>):
    /// it lines up and goes through, and never into the walls beside it.
    /// </summary>
    public sealed class WayRoundTests
    {
        private const float Tick = 1f / 30f;
        private const float Radius = 0.36f;
        private const float HalfDepth = 0.5f;

        private static readonly DriveSpec Spec = new() { Speed = 3f, TurnRate = 180f, Acceleration = 6f, Coast = 8f, Brake = 15f, ReverseShare = 0.5f };

        [Test]
        public void ItGoesThroughAheadAndBacking([Values(0f, 10f, 20f, 30f, 40f, 45f, -40f)] float keys, [Values(-0.2f, 0f, 0.1f, 0.2f)] float off, [Values] bool back)
        {
            Doorway doorway = new(0.405f);
            // The line the keys point along meets the middle of the opening this far off it.
            Vector3 position = new(off - (Mathf.Tan(keys * Mathf.Deg2Rad) * 1.9f), 0f, -1.9f);
            float most = back ? 5f : 3.5f;
            float seconds = Drive(doorway, ref position, back ? keys + 180f : keys, keys, most, back);
            Assert.Less(seconds, most, "stuck at " + position);
            Assert.Less(Mathf.Abs(position.x), 0.5f, "through the opening, not round it");
        }

        /// <summary>
        /// The station's doorways have posts standing out from the wall: with a front corner in behind one, it couldn't go
        /// sideways to the opening and stood there.
        /// </summary>
        [Test]
        public void ItBacksOffAPostItsCornerIsBehind([Values(10f, 20f, 30f)] float keys, [Values(-1f, 1f)] float side)
        {
            Doorway doorway = new(0.405f, true);
            Vector3 position = new(-0.392f * side, 0f, -0.844f);
            float seconds = Drive(doorway, ref position, 0f, keys * side, 3f, false);
            Assert.Less(seconds, 3f, "stuck at " + position);
        }

        /// <summary>
        /// Along a wall, or nosed against a door that shut, its back had no room to swing out: steering away did nothing, or
        /// it followed the wall.
        /// </summary>
        [Test]
        public void ItPullsAwayFromAWall([Values(75f, 90f, 105f, 0f, 255f, 285f)] float yaw, [Values(135f, 150f, 180f, 210f, 225f)] float keys)
        {
            Doorway wall = new(0f);
            Vector3 position = new(0f, 0f, -HalfDepth - 0.4f);
            Assume.That(wall.Blocked(position, yaw), Is.Zero);
            Drive(wall, ref position, yaw, keys, 2.5f, false);
            Assert.Less(position.z, -HalfDepth - 1f, "still at the wall, at " + position);
        }

        [Test]
        public void APlainWallStillStopsIt()
        {
            Doorway wall = new(0f);
            Vector3 position = new(0.1f, 0f, -1.5f);
            Drive(wall, ref position, 0f, 0f, 2f, false);
            Assert.AreEqual(0.1f, position.x, 0.02f, "it doesn't wander off");
            Assert.AreEqual(-HalfDepth - 0.4f, position.z, 0.1f);
        }

        [Test]
        public void AnOpeningTooNarrowStaysShut()
        {
            Doorway narrow = new(0.3f);
            Vector3 position = new(0.05f, 0f, -1.5f);
            Drive(narrow, ref position, 0f, 0f, 3f, false);
            Assert.Less(position.z, -HalfDepth - 0.1f);
        }

        /// <summary>Drives until it is past the wall; returns how long that took.</summary>
        private static float Drive(Doorway room, ref Vector3 position, float yaw, float keys, float most, bool back)
        {
            DriveState state = new() { Reversing = back, ReverseYaw = keys };
            DriveInput input = new() { HasKeys = true, Yaw = keys };
            float time = 0f;
            float lastTurn = 0f;
            int swings = 0;
            for (; time < most && position.z < HalfDepth + 0.45f; time += Tick)
            {
                float before = yaw;
                float turned = DriveRules.Step(ref state, yaw, position, input, Spec, room, Tick, out Vector3 nudge);
                Vector3 motion = VehicleStep.WithRoom(room, position, turned, (DriveRules.Velocity(state, turned) * Tick) + nudge);
                Vector3 to = room.Slide(position, motion);
                DriveRules.Settle(ref state, to - position, turned, Tick);
                yaw = nudge != Vector3.zero && !DriveRules.MayStand(room, position, yaw, to, turned) ? yaw : turned;
                position = to;
                float turn = Mathf.DeltaAngle(before, yaw);
                swings += turn * lastTurn < 0f ? 1 : 0;
                lastTurn = Mathf.Abs(turn) > 0.5f ? turn : lastTurn;
                Assert.IsTrue(room.Free(position, Radius - 0.02f), "its body in a wall at " + position);
            }

            Assert.LessOrEqual(swings, 5, "it wavers");
            return time;
        }

        /// <summary>A wall along x with an opening round x = 0, and the janicart's footprint.</summary>
        private sealed class Doorway : IVehicleRoom
        {
            private readonly float _half;
            private readonly bool _posts;

            public Doorway(float half, bool posts = false)
            {
                _half = half;
                _posts = posts;
            }

            public int Blocked(Vector3 position, float yaw) =>
                Count(position, yaw, new Vector3(0f, 0f, -0.42f), 0.25f)
                + Count(position, yaw, new Vector3(-0.24f, 0f, 0.37f), 0.03f)
                + Count(position, yaw, new Vector3(0.24f, 0f, 0.37f), 0.03f);

            public bool Clear(Vector3 position, float yaw) => Free(position, Radius - 0.02f) && Blocked(position, yaw) == 0;

            public bool Free(Vector3 at, float radius) =>
                Out(at, 1f).magnitude >= radius && Out(at, -1f).magnitude >= radius
                && (!_posts || (OutOfPost(at, 1f).magnitude >= radius && OutOfPost(at, -1f).magnitude >= radius));

            public Vector3 Slide(Vector3 from, Vector3 motion)
            {
                for (int i = 0; i < 12; i++)
                {
                    from += i % 3 == 0 ? motion / 4f : Vector3.zero;
                    foreach (float side in new[] { 1f, -1f })
                    {
                        Vector3 away = Out(from, side);
                        from += away.magnitude < Radius ? away.normalized * (Radius - away.magnitude) : Vector3.zero;
                        away = _posts ? OutOfPost(from, side) : Vector3.zero;
                        from += away != Vector3.zero && away.magnitude < Radius ? away.normalized * (Radius - away.magnitude) : Vector3.zero;
                    }
                }

                return from;
            }

            private int Count(Vector3 position, float yaw, Vector3 spot, float radius) =>
                Free(position + (Quaternion.Euler(0f, yaw, 0f) * spot), radius) ? 0 : 1;

            /// <summary>From the nearest point of the wall on that side to <paramref name="at"/>.</summary>
            private Vector3 Out(Vector3 at, float side)
            {
                float x = Mathf.Max(at.x * side, _half) * side;
                float deep = _posts ? 0.42f : HalfDepth;
                return new Vector3(at.x - x, 0f, at.z - Mathf.Clamp(at.z, -deep, deep));
            }

            private static Vector3 OutOfPost(Vector3 at, float side) =>
                new(at.x - (Mathf.Clamp(at.x * side, 0.5f, 0.6f) * side), 0f, at.z - Mathf.Clamp(at.z, -HalfDepth, HalfDepth));
        }
    }
}
