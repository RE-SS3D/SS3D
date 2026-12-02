using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The owner's movement, drop and get-up reports (2026-11-29): movement follows input with inertia and a body facing where
    /// it goes turns round in an arc (MovementInertia), a hand opens as it lets go (HumanoidHandRelease), and a body that gets
    /// up beside a wall stands clear of it (StandUpClearance).
    /// </summary>
    public class MovementFeelTests
    {
        private static float SecondsToReach(Vector3 from, Vector3 to, float share, float dt)
        {
            Vector3 current = from;
            Vector3 rate = Vector3.zero;
            float goal = Vector3.Distance(from, to) * (1f - share);
            for (float t = 0f; t < 3f; t += dt)
            {
                if (Vector3.Distance(current, to) <= goal)
                {
                    return t;
                }

                current = MovementInertia.Step(current, to, ref rate, dt);
            }

            return float.PositiveInfinity;
        }

        [Test]
        public void Movement_GathersSpeed_AndStopsSooner_WhateverTheFrameRate()
        {
            Vector3 run = Vector3.forward;
            foreach (float dt in new[] { 1f / 30f, 1f / 60f, 1f / 144f })
            {
                float start = SecondsToReach(Vector3.zero, run, 0.9f, dt);
                float stop = SecondsToReach(run, Vector3.zero, 0.9f, dt);
                Assert.That(start, Is.InRange(0.3f, 0.45f), $"A run gathers speed over about a third of a second (dt {dt:F3}).");
                Assert.That(stop, Is.InRange(0.18f, 0.32f), $"A stop settles in about a quarter of a second (dt {dt:F3}).");
                Assert.Less(stop, start, "Stopping is quicker than starting, so a release plants rather than slides.");
            }
        }

        [Test]
        public void Movement_CurvesThroughATurn_AndComesToRest()
        {
            Vector3 current = Vector3.forward;
            Vector3 rate = Vector3.zero;
            current = MovementInertia.Step(current, Vector3.right, ref rate, 1f / 60f);
            Assert.Greater(current.z, 0.8f, "A turn does not snap: the body still carries most of its forward speed a frame later.");
            Assert.Greater(current.x, 0f, "It has started to turn.");

            for (int i = 0; i < 120; i++)
            {
                current = MovementInertia.Step(current, Vector3.zero, ref rate, 1f / 60f);
            }

            Assert.AreEqual(Vector3.zero, current, "With no input it comes to rest exactly.");
            Assert.AreEqual(Vector3.zero, rate);
        }

        /// <summary>A body facing where it goes, as <c>HumanoidLivingController</c> moves and turns it in Peaceful.</summary>
        private sealed class Walker
        {
            /// <summary>World metres per second per gait unit (the Human's <c>_movementSpeed</c>).</summary>
            private const float WorldSpeed = 5f;

            public readonly MovementFeel Feel = new();
            public Vector3 Movement;
            public Vector3 Position;
            public Quaternion Facing = Quaternion.identity;
            private MovementInertia.State _state;

            public float Yaw => Facing.eulerAngles.y;

            public void Step(Vector3 target, float dt)
            {
                Movement = MovementInertia.StepTurning(Movement, target, Facing * Vector3.forward, ref _state, dt, Feel);
                Position += Movement * (WorldSpeed * dt);
                if (Movement.sqrMagnitude > 1e-8f)
                {
                    Facing = Quaternion.RotateTowards(Facing, Quaternion.LookRotation(Movement), Feel.FacingTurnRate * dt);
                }
            }

            public void Run(Vector3 target, float seconds, float dt)
            {
                for (float t = 0f; t < seconds; t += dt)
                {
                    Step(target, dt);
                }
            }
        }

        [Test]
        public void WalkingReversal_TurnsRoundInAShortArc_WithoutStoppingOrSpinning([Values(1f / 30f, 1f / 60f, 1f / 144f)] float dt)
        {
            // The owner's report (2026-11-29): a 180 rotated the body in place instead of turning it round.
            Walker walker = new();
            Vector3 walk = Vector3.forward * MovementInertia.WalkGait;
            walker.Run(walk, 1f, dt);
            Vector3 start = walker.Position;
            float facedAt = -1f;
            float slowest = float.MaxValue;
            float fastestTurn = 0f;
            float widest = 0f;
            float yaw = walker.Yaw;
            for (float t = 0f; t < 2f; t += dt)
            {
                walker.Step(-walk, dt);
                fastestTurn = Mathf.Max(fastestTurn, Mathf.Abs(Mathf.DeltaAngle(yaw, walker.Yaw)) / dt);
                yaw = walker.Yaw;
                widest = Mathf.Max(widest, Mathf.Abs(walker.Position.x - start.x));
                if (facedAt < 0f)
                {
                    slowest = Mathf.Min(slowest, walker.Movement.magnitude);
                    if (Quaternion.Angle(walker.Facing, Quaternion.LookRotation(Vector3.back)) < 10f)
                    {
                        facedAt = t + dt;
                    }
                }
            }

            Debug.Log($"[MovementFeelTests] walking 180 at dt {dt:F3}: faced back after {facedAt:F2} s, slowest {slowest:F3}, fastest turn {fastestTurn:F0}°/s, arc {widest:F2} m wide");
            Assert.That(facedAt, Is.InRange(0.25f, 0.7f), "It turns round within a step or two, not in a flash or a long loop.");
            Assert.Greater(slowest, walk.magnitude * 0.12f, "It plants and turns, but keeps moving instead of stopping to spin on the spot.");
            Assert.LessOrEqual(fastestTurn, walker.Feel.StandingTurnRate + 1f, "It never turns faster than a person does.");
            Assert.That(widest, Is.InRange(0.03f, 0.2f), "Its path is a short arc, well within a tile (the owner found 0.46 m and then 0.32 m too wide).");
            Assert.That(walker.Movement.magnitude, Is.EqualTo(walk.magnitude).Within(0.01f), "It walks on at full speed afterwards.");
            Assert.Less(Vector3.Angle(walker.Movement, Vector3.back), 1f);
        }

        [Test]
        public void SettingOffBehind_TurnsIntoTheFirstStep()
        {
            Walker walker = new();
            const float dt = 1f / 60f;
            Vector3 back = Vector3.back * MovementInertia.WalkGait;
            walker.Step(back, dt);
            Assert.Greater(Vector3.Dot(walker.Movement.normalized, Vector3.forward), 0.9f, "It sets off the way it faces, not backward.");

            float facedAt = -1f;
            float forward = 0f;
            for (float t = dt; t < 1.5f && facedAt < 0f; t += dt)
            {
                walker.Step(back, dt);
                forward = Mathf.Max(forward, walker.Position.z);
                if (Quaternion.Angle(walker.Facing, Quaternion.LookRotation(Vector3.back)) < 10f)
                {
                    facedAt = t + dt;
                }
            }

            Assert.That(facedAt, Is.InRange(0.2f, 0.7f), "It turns round as it sets off.");
            Assert.Less(forward, 0.25f, "It hardly drifts the wrong way while it turns.");
        }

        [Test]
        public void GentleTurn_KeepsItsSpeed_AndReleasing_StopsAlongItsWay()
        {
            Walker walker = new();
            const float dt = 1f / 60f;
            Vector3 walk = Vector3.right * MovementInertia.WalkGait;
            walker.Run(walk, 1f, dt);
            Vector3 veer = Quaternion.Euler(0f, 30f, 0f) * walk;
            float slowest = float.MaxValue;
            for (int i = 0; i < 30; i++)
            {
                walker.Step(veer, dt);
                slowest = Mathf.Min(slowest, walker.Movement.magnitude);
            }

            Assert.Greater(slowest, walk.magnitude * 0.98f, "A gentle turn does not slow the walk.");
            Vector3 way = walker.Movement.normalized;
            for (int i = 0; i < 60; i++)
            {
                walker.Step(Vector3.zero, dt);
                if (walker.Movement != Vector3.zero)
                {
                    Assert.Greater(Vector3.Dot(walker.Movement.normalized, way), 0.999f, "A release stops along the way it went.");
                }
            }

            Assert.AreEqual(Vector3.zero, walker.Movement, "It comes to rest exactly.");
        }

        [Test]
        public void HandRelease_OpensQuickly_HoldsAMoment_AndClosesAgain()
        {
            Assert.AreEqual(0f, HumanoidHandRelease.Weight(0f));
            Assert.Greater(HumanoidHandRelease.Weight(0.05f), 0.5f * HumanoidHandRelease.OpenShare, "It opens within a few frames.");
            Assert.AreEqual(HumanoidHandRelease.OpenShare, HumanoidHandRelease.Weight(0.15f), 1e-5f, "It holds open a moment.");
            float last = HumanoidHandRelease.OpenShare;
            for (float t = 0.2f; t < HumanoidHandRelease.Seconds; t += 0.02f)
            {
                float weight = HumanoidHandRelease.Weight(t);
                Assert.LessOrEqual(weight, last + 1e-5f, "It closes steadily.");
                last = weight;
            }

            Assert.AreEqual(0f, HumanoidHandRelease.Weight(HumanoidHandRelease.Seconds), "Then the animation has the fingers again.");

            // The forearm flicks up first, swings back less, and settles.
            float peak = 0f;
            float swingBack = 0f;
            for (float t = 0f; t < HumanoidHandRelease.FlailSeconds; t += 0.005f)
            {
                float flail = HumanoidHandRelease.Flail(t);
                peak = Mathf.Max(peak, flail);
                swingBack = Mathf.Min(swingBack, flail);
            }

            Assert.AreEqual(0f, HumanoidHandRelease.Flail(0f));
            Assert.Greater(HumanoidHandRelease.Flail(0.07f), 0.4f, "It flicks up at once.");
            Assert.Less(-swingBack, peak * 0.5f, "The swing back is smaller.");
            Assert.AreEqual(0f, HumanoidHandRelease.Flail(HumanoidHandRelease.FlailSeconds), "It has settled.");
        }

        [Test]
        public void StandingUp_BesideAWall_StandsClearOfIt()
        {
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                // A wall 1 m thick whose near face is 0.5 m ahead of where the body lies.
                wall.transform.position = new Vector3(0f, 1.5f, 1f);
                wall.transform.localScale = new Vector3(4f, 3f, 1f);
                Physics.SyncTransforms();
                const float radius = 0.3f;

                // The get-up wanted the root 0.7 m ahead, inside the wall: it stops short of the face.
                Vector3 root = StandUpClearance.Resolve(new Vector3(0f, 0.15f, 0f), new Vector3(0f, 0f, 0.7f), radius, 1.8f, 0.3f);
                Assert.That(root.z, Is.LessThanOrEqualTo(0.5f - radius + 0.001f), "The standing body stays out of the wall.");
                Assert.That(root.z, Is.GreaterThan(0.1f), "It goes as far toward where it wanted to stand as the wall lets it.");

                // A root that overlaps the wall's face from the open side is pushed back out.
                Vector3 pushed = StandUpClearance.Resolve(new Vector3(0f, 0.15f, 0.35f), new Vector3(0f, 0f, 0.35f), radius, 1.8f, 0.3f);
                Assert.That(pushed.z, Is.LessThanOrEqualTo(0.5f - radius + 0.001f), "An overlapping capsule is pushed out of the wall.");

                // In the open nothing moves.
                Vector3 open = StandUpClearance.Resolve(new Vector3(0f, 0.15f, -2f), new Vector3(0f, 0f, -2.6f), radius, 1.8f, 0.3f);
                Assert.That(Vector3.Distance(open, new Vector3(0f, 0f, -2.6f)), Is.LessThan(1e-4f));
            }
            finally
            {
                Object.DestroyImmediate(wall);
            }
        }
    }
}
