using System;
using System.Reflection;
using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Driving;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Body network state Phase 4 (Documents/architecture/systems/body-network.md): prediction replays the owner's inputs
    /// from the server's state, so <see cref="BodyMoveStep"/> must give the same result from the same state and inputs at the
    /// fixed tick delta, and a replay from a state saved mid-walk must land exactly where the unbroken walk did. The open-floor
    /// step (<see cref="BodyMoveStep.StepOpen"/>) stands in for the controller's collision move.
    /// </summary>
    public class BodyStepDeterminismTests
    {
        /// <summary>One tick at SS3D's 30 Hz tick rate (Boot.unity's TimeManager).</summary>
        private const float TickDelta = 1f / 30f;

        /// <summary>World metres per second per gait unit (the Human's <c>_movementSpeed</c>).</summary>
        private const float WorldSpeed = 5f;

        /// <summary>The Human's <c>_combatRotationLerpMultiplier</c>.</summary>
        private const float CombatTurnRate = 3.5f;

        private static readonly MovementFeel Feel = new();

        private static BodyMoveState Step(BodyMoveState state, BodyMoveInput input)
        {
            BodyMoveStep.StepOpen(ref state, input, Feel, CombatTurnRate, WorldSpeed, TickDelta);
            return state;
        }

        private static BodyMoveInput Heading(Vector3 intent) => new() { Intent = intent, TurnsWithHeading = true, Facing = BodyFacing.Movement };

        private static BodyMoveInput Crawling(BodyMoveInput input)
        {
            input.Crawls = true;
            return input;
        }

        /// <summary>
        /// A walk, a run, a turn, a reversal, a strafe at an aim, a throw's turn, a look's, a held facing and a stop: 195 ticks. The
        /// held facing eases round (since 2026-12-08), so it holds a second to arrive.
        /// </summary>
        private static BodyMoveInput InputAt(int tick)
        {
            Vector3 walk = Vector3.forward * MovementInertia.WalkGait;
            return tick switch
            {
                < 20 => Heading(walk),
                < 40 => Heading(Vector3.forward * MovementInertia.RunGait),
                < 60 => Heading(Vector3.right * MovementInertia.RunGait),
                < 85 => Heading(Vector3.left * MovementInertia.WalkGait),
                < 110 => new BodyMoveInput { Intent = Vector3.back * MovementInertia.WalkGait, Facing = BodyFacing.Aim, FacingYaw = 200f },
                < 125 => new BodyMoveInput { Intent = Vector3.right * MovementInertia.WalkGait, Facing = BodyFacing.Throw, FacingYaw = 45f },
                < 135 => new BodyMoveInput { Facing = BodyFacing.Look, FacingYaw = 100f },
                < 165 => new BodyMoveInput { Facing = BodyFacing.Held, FacingYaw = 300f },
                _ => new BodyMoveInput(),
            };
        }

        private const int Ticks = 195;

        private static BodyMoveState Start => new()
        {
            Position = new Vector3(3f, 0f, -2f),
            Rotation = Quaternion.Euler(0f, 30f, 0f),
            MovedShare = 1f,
        };

        private static BodyMoveState RunFrom(BodyMoveState state, int from, int to)
        {
            for (int tick = from; tick < to; tick++)
            {
                state = Step(state, InputAt(tick));
            }

            return state;
        }

        private static void AssertSame(BodyMoveState expected, BodyMoveState actual, string because)
        {
            // Exact, not within a tolerance: a reconcile compares the replay with what the owner predicted.
            Assert.IsTrue(expected.Position.Equals(actual.Position), because + " (position)");
            Assert.IsTrue(expected.Rotation.Equals(actual.Rotation), because + " (rotation)");
            Assert.IsTrue(expected.Movement.Equals(actual.Movement), because + " (movement)");
            Assert.IsTrue(expected.Inertia.Rate.Equals(actual.Inertia.Rate), because + " (inertia rate)");
            Assert.AreEqual(expected.Inertia.SpeedRate, actual.Inertia.SpeedRate, 0f, because);
            Assert.AreEqual(expected.Inertia.TurnSign, actual.Inertia.TurnSign, 0f, because);
            Assert.AreEqual(expected.Inertia.YawRate, actual.Inertia.YawRate, 0f, because);
            Assert.AreEqual(expected.ThrowTurnRate, actual.ThrowTurnRate, 0f, because);
            Assert.AreEqual(expected.LookTurnRate, actual.LookTurnRate, 0f, because);
            Assert.AreEqual(expected.MovedShare, actual.MovedShare, 0f, because);
            Assert.IsTrue(expected.CoastVelocity.Equals(actual.CoastVelocity), because + " (coast)");
        }

        [Test]
        public void TheSameInputsFromTheSameState_GiveTheSameStep()
        {
            BodyMoveState first = RunFrom(Start, 0, Ticks);
            BodyMoveState second = RunFrom(Start, 0, Ticks);
            AssertSame(first, second, "The server and the owner step the same inputs to the same place.");
            Assert.Greater(Vector3.Distance(Start.Position, first.Position), 3f, "The path goes somewhere.");
            Assert.AreEqual(300f, first.Rotation.eulerAngles.y, 0.01f, "The held facing stays after the stop.");
        }

        [Test]
        public void AReplayFromASavedState_LandsWhereTheUnbrokenWalkDid([Values(1, 30, 50, 72, 95, 120, 130, 135)] int savedAt)
        {
            BodyMoveState unbroken = RunFrom(Start, 0, Ticks);
            BodyMoveState saved = RunFrom(Start, 0, savedAt);
            BodyMoveState replayed = RunFrom(saved, savedAt, Ticks);
            AssertSame(unbroken, replayed, $"The state saved at tick {savedAt} holds everything the step carries.");
        }

        /// <summary>
        /// The server saves its step in a <see cref="BodyMoveReconcile"/> and the owner replays from that, so a field the pair
        /// leaves out replays from the owner's own guess. A new step field fails here until it has a value below and a line in
        /// both <see cref="BodyMoveReconcile.FromMove"/> and <see cref="BodyMoveReconcile.RestoreMove"/>.
        /// </summary>
        [Test]
        public void AReconcile_CarriesEveryFieldOfTheStep()
        {
            BodyMoveState saved = new()
            {
                Position = Vector3.one,
                Rotation = Quaternion.Euler(0f, 30f, 0f),
                Movement = new Vector3(0.3f, 0f, 0.1f),
                Inertia = new MovementInertia.State { Rate = Vector3.right, SpeedRate = 2f, TurnSign = -1f, YawRate = 40f },
                ThrowTurnRate = 50f,
                LookTurnRate = 60f,
                Floating = true,
                CoastVelocity = new Vector3(0f, 0f, 1.5f),
                Wind = new Vector3(0.5f, 0f, 0f),
                Shove = new Vector3(0f, 0f, 2.5f),
                MovedShare = 0.7f,
                SeatSpin = -120f,
                Brace = new Vector3(-4.5f, 0f, 0f),
                Drive = new DriveState { Speed = -1.2f, Reversing = true, ReverseYaw = 80f, LinesUp = true, Axis = 90f },
                Hold = 0.4f,
            };

            BodyMoveState restored = default;
            BodyMoveReconcile.FromMove(saved).RestoreMove(ref restored);
            foreach (FieldInfo field in typeof(BodyMoveState).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                object value = field.GetValue(saved);
                Assert.AreNotEqual(Activator.CreateInstance(field.FieldType), value, field.Name + " needs a value above, or this proves nothing");
                if (field.Name is nameof(BodyMoveState.Position) or nameof(BodyMoveState.Rotation))
                {
                    continue; // The controller puts the root's own pose in the reconcile, and back on the root.
                }

                if (field.Name is nameof(BodyMoveState.Brace))
                {
                    continue; // Every step's Plan sets it from the input before the push reads it.
                }

                Assert.AreEqual(value, field.GetValue(restored), field.Name + " is lost between the server's step and the owner's replay");
            }
        }

        [Test]
        public void ALookCutOffMidTurn_LeavesNoSpeedForTheNextOne()
        {
            BodyMoveInput look = new() { Facing = BodyFacing.Look, FacingYaw = 170f };
            foreach (BodyMoveInput between in new[] { Heading(Vector3.forward * MovementInertia.WalkGait), new BodyMoveInput() })
            {
                BodyMoveState state = Start;
                for (int i = 0; i < 5; i++)
                {
                    state = Step(state, look);
                }

                Assert.Greater(Mathf.Abs(state.LookTurnRate), 10f, "It is turning when it is cut off.");
                state = Step(state, between);
                Assert.AreEqual(0f, state.LookTurnRate, $"{between.Facing}: the server never hears the owner's look start over, so the step itself forgets the speed.");
            }
        }

        [Test]
        public void EachFacing_TurnsTheBodyAsTheControllerDid()
        {
            BodyMoveState state = Start;
            float lastHeld = state.Rotation.eulerAngles.y;
            for (int i = 0; i < 30; i++)
            {
                state = Step(state, new BodyMoveInput { Facing = BodyFacing.Held, FacingYaw = 90f });
                float yaw = state.Rotation.eulerAngles.y;
                Assert.LessOrEqual(Mathf.Abs(Mathf.DeltaAngle(lastHeld, yaw)), BodyMoveStep.HeldTurnRate * TickDelta + 0.01f,
                    "A held facing eases round no faster than its rate, not a snap.");
                lastHeld = yaw;
            }

            Assert.AreEqual(90f, state.Rotation.eulerAngles.y, 0.01f, "It reaches the held yaw within a second.");

            state = Step(state, new BodyMoveInput { Facing = BodyFacing.Keep });
            Assert.AreEqual(90f, state.Rotation.eulerAngles.y, 0.01f, "Keep leaves it.");

            state = Step(state, new BodyMoveInput { Facing = BodyFacing.Aim, FacingYaw = 180f });
            float aimed = state.Rotation.eulerAngles.y;
            Assert.That(aimed, Is.InRange(90.5f, 179f), "An aim eases toward its yaw, not snaps.");

            BodyMoveState throwing = Start;
            float lastThrow = throwing.Rotation.eulerAngles.y;
            for (int i = 0; i < 30; i++)
            {
                throwing = Step(throwing, new BodyMoveInput { Facing = BodyFacing.Throw, FacingYaw = 120f });
                float yaw = throwing.Rotation.eulerAngles.y;
                Assert.LessOrEqual(Mathf.Abs(Mathf.DeltaAngle(lastThrow, yaw)), BodyMoveStep.ThrowTurnRate * TickDelta + 0.01f, "A throw turns no faster than its rate.");
                lastThrow = yaw;
            }

            Assert.AreEqual(120f, throwing.Rotation.eulerAngles.y, 0.5f, "It reaches the throw's yaw within a second.");

            BodyMoveState looking = Start;
            float lastLook = looking.Rotation.eulerAngles.y;
            for (int i = 0; i < 90; i++)
            {
                looking = Step(looking, new BodyMoveInput { Facing = BodyFacing.Look, FacingYaw = 120f });
                float yaw = looking.Rotation.eulerAngles.y;
                Assert.LessOrEqual(Mathf.Abs(Mathf.DeltaAngle(lastLook, yaw)), BodyMoveStep.LookTurnRate * TickDelta + 0.01f, "A look turns no faster than its rate.");
                lastLook = yaw;
            }

            Assert.AreEqual(120f, looking.Rotation.eulerAngles.y, 0.5f, "It follows the cursor round to its yaw.");
            Assert.Less(BodyMoveStep.LookTurnRate, BodyMoveStep.ThrowTurnRate, "A body turning to look is slower than one turning to throw.");
        }

        [Test]
        public void ACrawlingBody_TurnsNoFasterThanTheCrawlsRate_EveryWay()
        {
            // The owner, 2026-12-08: "could slow the lying a bit".
            float most = Feel.CrawlTurnRate * TickDelta + 0.01f;
            Vector3 ahead = Start.Rotation * Vector3.forward * MovementInertia.WalkGait;
            BodyMoveState crawling = Start;
            for (int i = 0; i < 20; i++)
            {
                crawling = Step(crawling, Crawling(Heading(ahead)));
            }

            BodyMoveState walking = crawling;
            BodyMoveState state = crawling;
            float lastYaw = state.Rotation.eulerAngles.y;
            for (int i = 0; i < 45; i++)
            {
                state = Step(state, Crawling(Heading(-ahead)));
                float yaw = state.Rotation.eulerAngles.y;
                Assert.LessOrEqual(Mathf.Abs(Mathf.DeltaAngle(lastYaw, yaw)), most, $"Tick {i}: the crawl turned round faster than its rate.");
                lastYaw = yaw;
            }

            Assert.Less(Vector3.Angle(state.Rotation * Vector3.forward, -ahead), 5f, "The crawl still turns round, in about a second.");

            for (int i = 0; i < 9; i++)
            {
                walking = Step(walking, Heading(-ahead));
                crawling = Step(crawling, Crawling(Heading(-ahead)));
            }

            Assert.Greater(Quaternion.Angle(Start.Rotation, walking.Rotation), Quaternion.Angle(Start.Rotation, crawling.Rotation) + 20f,
                "Standing, the same reversal turns faster than lying.");

            BodyMoveState aiming = Step(state, new BodyMoveInput { Facing = BodyFacing.Aim, FacingYaw = lastYaw + 170f, Crawls = true });
            Assert.LessOrEqual(Mathf.Abs(Mathf.DeltaAngle(lastYaw, aiming.Rotation.eulerAngles.y)), most, "Lying, an aim turns at the crawl's rate too.");
        }

        [Test]
        public void AStepAgainstAWall_CutsTheMovedShare()
        {
            BodyMoveState state = Start;
            Vector3 planned = Vector3.forward * 0.1f;
            for (int i = 0; i < 30; i++)
            {
                BodyMoveStep.Settle(ref state, planned, Vector3.zero, TickDelta);
            }

            Assert.Less(state.MovedShare, 0.01f, "Walking into a wall reads as standing.");
            BodyMoveStep.Settle(ref state, planned, planned, TickDelta);
            Assert.That(state.MovedShare, Is.InRange(0.3f, 0.4f), "It comes back over a few ticks (1 - e^(-12/30)).");
        }
    }
}
