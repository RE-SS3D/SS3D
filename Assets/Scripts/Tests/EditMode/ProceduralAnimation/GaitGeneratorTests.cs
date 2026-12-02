using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEngine;

namespace EditorTests
{
    public class GaitGeneratorTests
    {
        private const float Dt = 1f / 60f;
        private const float IdleHalfWidth = 0.15f;

        private static bool FlatFloor(Vector3 point, out Vector3 groundPoint, out Vector3 groundNormal)
        {
            groundPoint = new Vector3(point.x, 0f, point.z);
            groundNormal = Vector3.up;
            return true;
        }

        private sealed class Simulation
        {
            public readonly GaitGenerator Gait = new(new GaitSettings(), IdleHalfWidth);
            public Vector3 Position;
            public float Yaw;
            public readonly List<float> LiftSides = new();
            public float MaxPlantedDrift;
            public bool SawBothFeetDown = true;
            public bool SawFlight;
            public bool SawNoFootDownWhileWalking;
            public float LimpFoot;
            public float Limp;
            /// <summary>Highest lift each foot reached in a stride step (left, right).</summary>
            public readonly float[] MaxLift = new float[2];
            /// <summary>Sum and count of how far ahead of the root each foot landed from a stride step (left, right).</summary>
            public readonly float[] LandingAhead = new float[2];
            public readonly int[] Landings = new int[2];

            private readonly Dictionary<FootState, Vector3> _plants = new();

            public Simulation()
            {
                Gait.Reset(Position, Yaw, FlatFloor);
            }

            public void Run(Vector3 velocity, float yawRate, float seconds)
            {
                int frames = Mathf.RoundToInt(seconds / Dt);
                for (int i = 0; i < frames; i++)
                {
                    Step(velocity, yawRate);
                }
            }

            private void Step(Vector3 velocity, float yawRate)
            {
                bool leftWasSwinging = Gait.Left.IsSwinging;
                bool rightWasSwinging = Gait.Right.IsSwinging;
                Position += velocity * Dt;
                Yaw += yawRate * Dt;
                Gait.Tick(new GaitInput
                {
                    RootPosition = Position,
                    RootYaw = Yaw,
                    Velocity = velocity,
                    YawRate = yawRate,
                    DeltaTime = Dt,
                    LimpFoot = LimpFoot,
                    Limp = Limp,
                }, FlatFloor);

                Record(Gait.Left, leftWasSwinging);
                Record(Gait.Right, rightWasSwinging);
                Measure(Gait.Left, 0, leftWasSwinging, velocity);
                Measure(Gait.Right, 1, rightWasSwinging, velocity);
                bool leftAir = Gait.Left.IsSwinging;
                bool rightAir = Gait.Right.IsSwinging;
                if (leftAir && rightAir)
                {
                    SawFlight = true;
                    if (Gait.DutyFactor > 0.5f)
                    {
                        SawNoFootDownWhileWalking = true;
                    }
                }
            }

            private void Measure(FootState foot, int side, bool wasSwinging, Vector3 velocity)
            {
                if (foot.IsSwinging && foot.IsGaitStep)
                {
                    MaxLift[side] = Mathf.Max(MaxLift[side], foot.Lift);
                }

                if (wasSwinging && !foot.IsSwinging && velocity.sqrMagnitude > 0.01f)
                {
                    LandingAhead[side] += Vector3.Dot(foot.PlantPoint - Position, velocity.normalized);
                    Landings[side]++;
                }
            }

            private void Record(FootState foot, bool wasSwinging)
            {
                if (foot.IsSwinging && !wasSwinging)
                {
                    LiftSides.Add(foot.Side);
                    _plants.Remove(foot);
                    return;
                }

                if (foot.IsSwinging)
                {
                    return;
                }

                if (!_plants.TryGetValue(foot, out Vector3 plant))
                {
                    _plants[foot] = foot.Point;
                    return;
                }

                MaxPlantedDrift = Mathf.Max(MaxPlantedDrift, Vector3.Distance(plant, foot.Point));
            }
        }

        [Test]
        public void StandingStill_TakesNoSteps()
        {
            Simulation sim = new();

            sim.Run(Vector3.zero, 0f, 2f);

            Assert.AreEqual(0, sim.LiftSides.Count);
            Assert.AreEqual(-IdleHalfWidth, sim.Gait.Left.Point.x, 0.0001f);
            Assert.AreEqual(IdleHalfWidth, sim.Gait.Right.Point.x, 0.0001f);
        }

        [Test]
        public void Walking_AlternatesFeetAtTheStrideFrequency()
        {
            Simulation sim = new();
            float speed = sim.Gait.Settings.WalkSpeed;

            sim.Run(new Vector3(0f, 0f, speed), 0f, 6f);

            float expectedSteps = 2f * sim.Gait.Settings.WalkStrideFrequency * 6f;
            Assert.That(sim.LiftSides.Count, Is.InRange(expectedSteps - 2f, expectedSteps + 2f));
            for (int i = 1; i < sim.LiftSides.Count; i++)
            {
                Assert.AreNotEqual(sim.LiftSides[i - 1], sim.LiftSides[i], $"Step {i} lifted the same foot twice in a row.");
            }
        }

        [Test]
        public void Walking_PlantedFeetNeverSlide()
        {
            Simulation sim = new();

            sim.Run(new Vector3(0.4f, 0f, 1.3f), 0f, 5f);
            sim.Run(new Vector3(-1f, 0f, 0.2f), 25f, 3f);

            Assert.That(sim.MaxPlantedDrift, Is.LessThan(0.0001f));
        }

        [Test]
        public void Walking_AlwaysKeepsAFootDown()
        {
            Simulation sim = new();

            sim.Run(new Vector3(0f, 0f, sim.Gait.Settings.WalkSpeed), 0f, 5f);

            Assert.IsFalse(sim.SawNoFootDownWhileWalking);
        }

        [Test]
        public void StartingToWalk_NoFootIsLeftBehind()
        {
            // The body reaches walking speed within a few frames (as the player controller does), so the first step is
            // planned at a crawl. It has to keep up, or the planted foot drags far behind and then hops.
            Simulation sim = new();
            float speed = sim.Gait.Settings.WalkSpeed;
            float maxBehind = 0f;
            for (int i = 0; i < 90; i++)
            {
                float rampedSpeed = speed * Mathf.Clamp01((i + 1) / 8f);
                sim.Run(new Vector3(0f, 0f, rampedSpeed), 0f, Dt);
                foreach (FootState foot in new[] { sim.Gait.Left, sim.Gait.Right })
                {
                    if (!foot.IsSwinging)
                    {
                        maxBehind = Mathf.Max(maxBehind, sim.Position.z - foot.PlantPoint.z);
                    }
                }
            }

            Assert.IsFalse(sim.SawNoFootDownWhileWalking, "Both feet left the floor while walking.");
            Assert.That(maxBehind, Is.LessThan(0.6f), "A planted foot was left far behind the body.");
        }

        [Test]
        public void StartingToWalk_DuringACorrectionStep_NoFootIsLeftBehind([Values(0, 4, 8, 10, 12, 16)] int framesIntoTheStep)
        {
            // The owner's report (2026-11-29): the legs lag behind. A turn on the spot (or the feet settling after a stop) has a
            // foot in a correction step when the walk starts, which the movement's inertia (MovementInertia) makes common: the
            // body stays below walking speed longer. The planted foot must not wait out its turn while the other steps twice.
            Simulation sim = new();
            int turning = 0;
            while (!sim.Gait.Left.IsSwinging && !sim.Gait.Right.IsSwinging && turning++ < 120)
            {
                sim.Run(Vector3.zero, 150f, Dt);
            }

            Assert.IsTrue(sim.Gait.Left.IsSwinging || sim.Gait.Right.IsSwinging, "Turning on the spot starts a correction step.");
            sim.Run(Vector3.zero, 0f, framesIntoTheStep * Dt);
            int liftsBefore = sim.LiftSides.Count;

            Vector3 forward = Quaternion.Euler(0f, sim.Yaw, 0f) * Vector3.forward;
            Vector3 target = forward * sim.Gait.Settings.WalkSpeed;
            Vector3 velocity = Vector3.zero;
            Vector3 rate = Vector3.zero;
            float maxBehind = 0f;
            for (int i = 0; i < 120; i++)
            {
                velocity = SS3D.Systems.Entities.Humanoid.MovementInertia.Step(velocity, target, ref rate, Dt);
                sim.Run(velocity, 0f, Dt);
                foreach (FootState foot in new[] { sim.Gait.Left, sim.Gait.Right })
                {
                    if (!foot.IsSwinging)
                    {
                        maxBehind = Mathf.Max(maxBehind, Vector3.Dot(sim.Position - foot.PlantPoint, forward));
                    }
                }
            }

            Assert.IsFalse(sim.SawNoFootDownWhileWalking, "Both feet left the floor while walking.");
            Assert.That(maxBehind, Is.LessThan(0.6f), "A planted foot was left far behind the body.");
            for (int i = Mathf.Max(1, liftsBefore); i < sim.LiftSides.Count; i++)
            {
                Assert.AreNotEqual(sim.LiftSides[i - 1], sim.LiftSides[i], $"Step {i} lifted the same foot twice in a row.");
            }
        }

        [Test]
        public void Running_HasAFlightPhase()
        {
            Simulation sim = new();

            sim.Run(new Vector3(0f, 0f, sim.Gait.Settings.RunSpeed), 0f, 4f);

            Assert.IsTrue(sim.SawFlight);
        }

        [Test]
        public void Walking_FeetStayNearTheBody()
        {
            Simulation sim = new();

            sim.Run(new Vector3(0f, 0f, sim.Gait.Settings.WalkSpeed), 0f, 5f);

            foreach (FootState foot in new[] { sim.Gait.Left, sim.Gait.Right })
            {
                Vector3 offset = foot.Point - sim.Position;
                offset.y = 0f;
                Assert.That(offset.magnitude, Is.LessThan(1f));
            }
        }

        [Test]
        public void TurningInPlace_CorrectionStepsFollowTheBody()
        {
            Simulation sim = new();

            sim.Run(Vector3.zero, 180f, 0.5f);
            sim.Run(Vector3.zero, 0f, 2.5f);

            Assert.That(sim.LiftSides.Count, Is.GreaterThanOrEqualTo(2));
            foreach (FootState foot in new[] { sim.Gait.Left, sim.Gait.Right })
            {
                Assert.IsFalse(foot.IsSwinging);
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(foot.PlantYaw, sim.Yaw)), Is.LessThan(sim.Gait.Settings.IdleStepYaw));
            }
        }

        [Test]
        public void Stopping_SettlesBothFeetUnderTheBody()
        {
            Simulation sim = new();

            sim.Run(new Vector3(0f, 0f, sim.Gait.Settings.WalkSpeed), 0f, 3f);
            sim.Run(Vector3.zero, 0f, 2.5f);

            Quaternion frame = Quaternion.Euler(0f, sim.Yaw, 0f);
            foreach (FootState foot in new[] { sim.Gait.Left, sim.Gait.Right })
            {
                Assert.IsFalse(foot.IsSwinging);
                Vector3 rest = sim.Position + (frame * new Vector3(foot.Side * IdleHalfWidth, 0f, 0f));
                Vector3 offset = foot.PlantPoint - rest;
                offset.y = 0f;
                Assert.That(offset.magnitude, Is.LessThan(sim.Gait.Settings.IdleStepDistance));
            }
        }

        [Test]
        public void Turnaround_FeetPivotInsteadOfTwistingOrJumping()
        {
            // The viewer's walk course end: full walking speed, then the velocity flips at once and the body turns 180°.
            Simulation sim = new();
            float speed = sim.Gait.Settings.WalkSpeed;
            sim.Run(new Vector3(0f, 0f, speed), 0f, 3f);

            float maxTwist = 0f;
            float maxFootSpeed = 0f;
            float maxPlantedReach = 0f;
            Vector3 lastLeft = sim.Gait.Left.Point;
            Vector3 lastRight = sim.Gait.Right.Point;
            for (int i = 0; i < 120; i++)
            {
                float yawRate = i < 18 ? 600f : 0f;
                sim.Run(new Vector3(0f, 0f, -speed), yawRate, Dt);
                foreach (FootState foot in new[] { sim.Gait.Left, sim.Gait.Right })
                {
                    maxTwist = Mathf.Max(maxTwist, Mathf.Abs(Mathf.DeltaAngle(foot.Yaw, sim.Yaw)));
                }

                maxFootSpeed = Mathf.Max(maxFootSpeed, Vector3.Distance(lastLeft, sim.Gait.Left.Point) / Dt, Vector3.Distance(lastRight, sim.Gait.Right.Point) / Dt);
                lastLeft = sim.Gait.Left.Point;
                lastRight = sim.Gait.Right.Point;
                foreach (FootState foot in new[] { sim.Gait.Left, sim.Gait.Right })
                {
                    if (!foot.IsSwinging)
                    {
                        Vector3 offset = foot.PlantPoint - sim.Position;
                        offset.y = 0f;
                        maxPlantedReach = Mathf.Max(maxPlantedReach, offset.magnitude);
                    }
                }
            }

            Assert.That(maxPlantedReach, Is.LessThan(1f), "A planted foot was left stretched behind the body.");
            Assert.That(maxTwist, Is.LessThanOrEqualTo(sim.Gait.Settings.MaxFootTwist + 0.01f));
            Assert.That(maxFootSpeed, Is.LessThan(12f), "A foot jumped during the turnaround.");
            Assert.That(sim.MaxPlantedDrift, Is.LessThan(0.0001f));
        }

        [Test]
        public void Turnaround_SwingingFootNeverFlipsSides([NUnit.Framework.Range(0, 33, 3)] int extraFrames)
        {
            // The reversal lands at a different point of the stride each case. A foot swinging while the body spins past
            // it must turn continuously: a jump from one side of its twist limit to the other flips the knee.
            Simulation sim = new();
            float speed = sim.Gait.Settings.WalkSpeed;
            sim.Run(new Vector3(0f, 0f, speed), 0f, 3f + (extraFrames * Dt));

            float maxYawStep = 0f;
            float lastLeft = sim.Gait.Left.Yaw;
            float lastRight = sim.Gait.Right.Yaw;
            for (int i = 0; i < 90; i++)
            {
                float yawRate = i < 12 ? 900f : 0f;
                sim.Run(new Vector3(0f, 0f, -speed), yawRate, Dt);
                maxYawStep = Mathf.Max(maxYawStep,
                    Mathf.Abs(Mathf.DeltaAngle(lastLeft, sim.Gait.Left.Yaw)),
                    Mathf.Abs(Mathf.DeltaAngle(lastRight, sim.Gait.Right.Yaw)));
                lastLeft = sim.Gait.Left.Yaw;
                lastRight = sim.Gait.Right.Yaw;
            }

            // The body turns 15° a frame; a foot may turn with it plus its own swing turn, never half a circle.
            Assert.That(maxYawStep, Is.LessThan(30f));
        }

        [Test]
        public void Strafing_FeetNeverPassThroughEachOther([Values(-1f, 1f)] float direction, [Values(1.05f, 2.5f)] float speed)
        {
            // Combat strafing (1.05 m/s walking, 2.5 m/s running) is too fast to side-step without crossing over. A foot
            // that crosses the other must pass in front of it, never through it.
            Simulation sim = new();
            float closestAlong = float.PositiveInfinity;
            for (int i = 0; i < 300; i++)
            {
                sim.Run(new Vector3(direction * speed, 0f, 0f), 0f, Dt);
                Vector3 apart = sim.Gait.Right.Point - sim.Gait.Left.Point;
                if (i > 30 && apart.x < 0.08f)
                {
                    closestAlong = Mathf.Min(closestAlong, Mathf.Abs(apart.z));
                }
            }

            Assert.That(closestAlong, Is.GreaterThan(0.18f), "The feet crossed side by side, through each other.");
        }

        [Test]
        public void StrafingThenStopping_LeavesEachFootOnItsOwnSide([Values(-1f, 1f)] float direction)
        {
            // Strafing crosses over on the way; stopping must not leave the legs crossed.
            Simulation sim = new();

            sim.Run(new Vector3(direction * 1.05f, 0f, 0f), 0f, 4f);
            sim.Run(Vector3.zero, 0f, 2.5f);

            Vector3 leftLocal = sim.Gait.Left.PlantPoint - sim.Position;
            Vector3 rightLocal = sim.Gait.Right.PlantPoint - sim.Position;
            Assert.That(rightLocal.x - leftLocal.x, Is.GreaterThan(sim.Gait.Settings.MinFootGap));
        }

        [TestCase(1f)]
        [TestCase(-1f)]
        public void Limping_TheBadFootDragsLow_AndLandsShort(float limpFoot)
        {
            Simulation sim = new() { LimpFoot = limpFoot, Limp = 1f };
            Vector3 velocity = new(0f, 0f, sim.Gait.Settings.WalkSpeed * 0.6f);

            sim.Run(velocity, 0f, 6f);

            int bad = limpFoot < 0f ? 0 : 1;
            int good = 1 - bad;
            Assert.That(sim.MaxLift[bad], Is.LessThan(sim.MaxLift[good] * (sim.Gait.Settings.LimpSwingHeight + 0.05f)),
                "At a full limp the bad foot's swing barely leaves the floor.");
            Assert.That(sim.Landings[bad], Is.GreaterThan(2));
            Assert.That(sim.LandingAhead[bad] / sim.Landings[bad], Is.LessThan(sim.LandingAhead[good] / sim.Landings[good]),
                "The bad foot lands less far ahead.");
            Assert.IsFalse(sim.SawNoFootDownWhileWalking, "Walking still keeps a foot down.");
        }

        [Test]
        public void NoLimp_LeavesBothFeetAlike()
        {
            Simulation sim = new() { LimpFoot = 1f, Limp = 0f };
            sim.Run(new Vector3(0f, 0f, sim.Gait.Settings.WalkSpeed * 0.6f), 0f, 6f);
            Assert.That(sim.MaxLift[1], Is.EqualTo(sim.MaxLift[0]).Within(0.01f));
        }

        [TestCase(1f, 0f, 1f)]
        [TestCase(-1f, 0f, -1f)]
        [TestCase(0f, -1f, 1f)]
        public void StandingStumble_StepsTheFootOnThePushSide_AlongThePush_ThenBack(float pushX, float pushZ, float expectedSide)
        {
            Simulation sim = new();
            sim.Run(Vector3.zero, 0f, 0.5f);
            Vector3 push = new Vector3(pushX, 0f, pushZ).normalized * 0.3f;

            FootState foot = sim.Gait.Stumble(push, sim.Position, sim.Yaw, FlatFloor);

            Assert.IsNotNull(foot);
            Assert.AreEqual(expectedSide, foot.Side, "With both feet down, the foot on the side the push goes toward steps (a straight push: the right).");
            Vector3 start = foot.PlantPoint;
            Assert.IsTrue(foot.IsStumbling);
            sim.Run(Vector3.zero, 0f, sim.Gait.Settings.StumbleStepDuration + Dt);
            Assert.IsFalse(foot.IsSwinging, "The stumble step has landed.");
            Assert.That(Vector3.Distance(foot.PlantPoint, start + push), Is.LessThan(0.001f), "It lands the push away from where it stood.");

            sim.Run(Vector3.zero, 0f, 1.5f);
            Vector3 rest = sim.Gait.IdleRestSpot(foot, sim.Position, sim.Yaw);
            Assert.That(Vector3.Distance(foot.PlantPoint, rest), Is.LessThan(sim.Gait.Settings.IdleStepDistance),
                "Standing, the next step brings the foot back under the body.");
        }

        [Test]
        public void WalkingStumble_IsTakenByTheFootInTheAir_AndTheWalkCarriesOn()
        {
            Simulation sim = new();
            float speed = sim.Gait.Settings.WalkSpeed;
            Vector3 velocity = new(0f, 0f, speed);
            sim.Run(velocity, 0f, 2f);
            while (sim.Gait.Left.IsSwinging == sim.Gait.Right.IsSwinging)
            {
                sim.Run(velocity, 0f, Dt);
            }

            FootState inAir = sim.Gait.Left.IsSwinging ? sim.Gait.Left : sim.Gait.Right;
            Vector3 landing = inAir.TargetPoint;
            Vector3 push = new(0.3f, 0f, 0f);

            FootState foot = sim.Gait.Stumble(push, sim.Position, sim.Yaw, FlatFloor);

            Assert.AreSame(inAir, foot, "The foot already in the air stumbles.");
            int lifts = sim.LiftSides.Count;
            sim.Run(velocity, 0f, sim.Gait.Settings.StumbleStepDuration + Dt);
            Assert.IsFalse(foot.IsSwinging);
            Assert.That(Vector3.Distance(foot.PlantPoint, landing + push), Is.LessThan(0.15f),
                "It lands about the push away from where it was going to land (kept off the other foot).");
            sim.Run(velocity, 0f, 3f);
            Assert.That(sim.LiftSides.Count - lifts, Is.GreaterThan(5), "The walk carries on.");
            Assert.IsFalse(sim.SawNoFootDownWhileWalking, "Walking still keeps a foot down.");
        }

        [Test]
        public void Stumble_WithoutAPush_DoesNothing()
        {
            Simulation sim = new();
            Assert.IsNull(sim.Gait.Stumble(Vector3.zero, sim.Position, sim.Yaw, FlatFloor));
            Assert.IsFalse(sim.Gait.Left.IsSwinging || sim.Gait.Right.IsSwinging);
        }
    }
}
