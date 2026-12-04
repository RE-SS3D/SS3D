using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Body network state Phase 4, P4.0 (Documents/architecture/2026-12_body-network-state.md): prediction replays the
    /// owner's inputs from the server's state, so the movement step must give the same result from the same state and
    /// inputs, at the fixed tick delta, and a replay from a state saved mid-walk must land exactly where the unbroken walk did.
    /// Until P4.1 pulls the living step into <c>BodyMoveStep</c>, this drives the pieces that carry between frames today
    /// (<see cref="MovementInertia"/> and the facing turn, as <c>HumanoidLivingController</c> and <c>MovementFeelTests</c>
    /// use them); P4.1 points it at the real step.
    /// </summary>
    public class BodyStepDeterminismTests
    {
        /// <summary>One tick at SS3D's 30 Hz tick rate (Boot.unity's TimeManager).</summary>
        private const float TickDelta = 1f / 30f;

        /// <summary>World metres per second per gait unit (the Human's <c>_movementSpeed</c>).</summary>
        private const float WorldSpeed = 5f;

        /// <summary>Everything that carries from one step to the next: what a reconcile restores.</summary>
        private struct StepState
        {
            public Vector3 Position;
            public Quaternion Facing;
            public Vector3 Movement;
            public MovementInertia.State Turning;
            public Vector3 SpringRate;
        }

        /// <summary>One tick's input: the way the owner asks to go (gait units) and whether it strafes (a combat stance).</summary>
        private struct StepInput
        {
            public Vector3 Intent;
            public bool Strafe;
        }

        private static readonly MovementFeel Feel = new();

        private static StepState Step(StepState state, StepInput input)
        {
            if (input.Strafe)
            {
                state.Movement = MovementInertia.Step(state.Movement, input.Intent, ref state.SpringRate, TickDelta);
            }
            else
            {
                state.Movement = MovementInertia.StepTurning(state.Movement, input.Intent, state.Facing * Vector3.forward, ref state.Turning, TickDelta, Feel);
            }

            state.Position += state.Movement * (WorldSpeed * TickDelta);
            if (!input.Strafe && state.Movement.sqrMagnitude > 1e-8f)
            {
                state.Facing = Quaternion.RotateTowards(state.Facing, Quaternion.LookRotation(state.Movement), Feel.FacingTurnRate * TickDelta);
            }

            return state;
        }

        /// <summary>A walk, a run, a turn, a reversal, a strafe and a stop: 150 ticks.</summary>
        private static StepInput InputAt(int tick)
        {
            Vector3 walk = Vector3.forward * MovementInertia.WalkGait;
            return tick switch
            {
                < 20 => new StepInput { Intent = walk },
                < 40 => new StepInput { Intent = Vector3.forward * MovementInertia.RunGait },
                < 60 => new StepInput { Intent = Vector3.right * MovementInertia.RunGait },
                < 85 => new StepInput { Intent = Vector3.left * MovementInertia.WalkGait },
                < 110 => new StepInput { Intent = Vector3.back * MovementInertia.WalkGait, Strafe = true },
                _ => new StepInput(),
            };
        }

        private const int Ticks = 150;

        private static StepState Start => new() { Position = new Vector3(3f, 0f, -2f), Facing = Quaternion.Euler(0f, 30f, 0f) };

        private static StepState RunFrom(StepState state, int from, int to)
        {
            for (int tick = from; tick < to; tick++)
            {
                state = Step(state, InputAt(tick));
            }

            return state;
        }

        private static void AssertSame(StepState expected, StepState actual, string because)
        {
            // Exact, not within a tolerance: a reconcile compares the replay with what the owner predicted.
            Assert.AreEqual(expected.Position, actual.Position, because);
            Assert.AreEqual(expected.Facing, actual.Facing, because);
            Assert.AreEqual(expected.Movement, actual.Movement, because);
            Assert.AreEqual(expected.Turning.Rate, actual.Turning.Rate, because);
            Assert.AreEqual(expected.Turning.SpeedRate, actual.Turning.SpeedRate, because);
            Assert.AreEqual(expected.Turning.TurnSign, actual.Turning.TurnSign, because);
            Assert.AreEqual(expected.Turning.YawRate, actual.Turning.YawRate, because);
            Assert.AreEqual(expected.SpringRate, actual.SpringRate, because);
        }

        [Test]
        public void TheSameInputsFromTheSameState_GiveTheSameStep()
        {
            StepState first = RunFrom(Start, 0, Ticks);
            StepState second = RunFrom(Start, 0, Ticks);
            AssertSame(first, second, "The server and the owner step the same inputs to the same place.");
            Assert.Greater(Vector3.Distance(Start.Position, first.Position), 3f, "The path goes somewhere.");
        }

        [Test]
        public void AReplayFromASavedState_LandsWhereTheUnbrokenWalkDid([Values(1, 30, 50, 72, 95, 120)] int savedAt)
        {
            StepState unbroken = RunFrom(Start, 0, Ticks);
            StepState saved = RunFrom(Start, 0, savedAt);
            StepState replayed = RunFrom(saved, savedAt, Ticks);
            AssertSame(unbroken, replayed, $"The state saved at tick {savedAt} holds everything the step carries.");
        }
    }
}
