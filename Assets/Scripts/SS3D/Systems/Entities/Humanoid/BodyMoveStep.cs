using SS3D.Systems.Entities.Humanoid.Driving;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>How a living body turns in one movement step (<see cref="BodyMoveStep"/>).</summary>
    public enum BodyFacing : byte
    {
        /// <summary>The body keeps the way it faces.</summary>
        Keep,

        /// <summary>It turns to where it moves, no faster than <see cref="MovementFeel.FacingTurnRate"/>.</summary>
        Movement,

        /// <summary>A gun aimed: it eases toward the aim's yaw.</summary>
        Aim,

        /// <summary>A throw readying or being thrown: it eases round to the throw's yaw.</summary>
        Throw,

        /// <summary>A held facing (an interaction, a swing): it eases round to the yaw quickly and stays on it.</summary>
        Held,

        /// <summary>A standing body following the cursor it looks at (<c>HeadLookAim</c>): it eases round to the yaw, slower than a throw.</summary>
        Look,
    }

    /// <summary>One tick's movement input, world space: what the owner's keys, camera and mouse came to.</summary>
    public struct BodyMoveInput
    {
        /// <summary>Where the body means to go, planar world, in gait units (walk 0.3, run 1.0).</summary>
        public Vector3 Intent;

        /// <summary>The movement turns with the body's heading (<see cref="MovementInertia.StepTurning"/>), not as a vector.</summary>
        public bool TurnsWithHeading;

        public BodyFacing Facing;

        /// <summary>The yaw <see cref="BodyFacing.Aim"/>, <see cref="BodyFacing.Throw"/>, <see cref="BodyFacing.Held"/> and <see cref="BodyFacing.Look"/> turn to, degrees.</summary>
        public float FacingYaw;

        /// <summary>Downed, crawling: the body turns, every way, no faster than <see cref="MovementFeel.CrawlTurnRate"/>.</summary>
        public bool Crawls;
    }

    /// <summary>
    /// What one movement step leaves for the next: everything a replay from a saved step needs (body network state Phase 4,
    /// Documents/architecture/systems/body-network.md). Gravity snaps to the floor, so there is no vertical speed.
    /// </summary>
    public struct BodyMoveState
    {
        public Vector3 Position;
        public Quaternion Rotation;

        /// <summary>The eased movement, gait units: <c>HumanoidController.TargetMovement</c>.</summary>
        public Vector3 Movement;

        public MovementInertia.State Inertia;

        /// <summary>
        /// The throw turn's rate, degrees per second (<see cref="BodyFacing.Throw"/>), and a held facing's after it
        /// (<see cref="BodyFacing.Held"/>), so the turn into a throw carries on into the hold at its release.
        /// </summary>
        public float ThrowTurnRate;

        /// <summary>The look turn's rate, degrees per second (<see cref="BodyFacing.Look"/>); 0 after a step that faces anything else.</summary>
        public float LookTurnRate;

        /// <summary>The body floats: no floor under it on the server's map (P4.4). Only the server's step decides it.</summary>
        public bool Floating;

        /// <summary>Planar coast velocity while floating, m/s.</summary>
        public Vector3 CoastVelocity;

        /// <summary>The wind the body feels, eased toward the air's, m/s (<see cref="BodyPushStep"/>).</summary>
        public Vector3 Wind;

        /// <summary>A blast's shove, dying away, m/s.</summary>
        public Vector3 Shove;

        /// <summary>The share (0–1) of the asked-for ground move the body made, smoothed.</summary>
        public float MovedShare;

        /// <summary>Seated in a fixed seat, how fast it spins, degrees a second (<see cref="Body.SeatRules.Spin"/>); 0 otherwise.</summary>
        public float SeatSpin;

        /// <summary>Riding a vehicle, how it drives (<see cref="VehicleStep"/>); at rest otherwise.</summary>
        public DriveState Drive;

        /// <summary>
        /// Just put on or beside furniture it climbs, how long it still stands where it was put, seconds (<see cref="ClimbStep"/>):
        /// the owner sends keys until it has heard of the climb, and they would walk it straight off again.
        /// </summary>
        public float Hold;

        /// <summary>
        /// The walk this tick's input asks for, m/s (<see cref="BodyMoveStep.BraceFor"/>). Walking into the wind braces the
        /// body: the wind can't push it back past a share of this (<see cref="AtmosWind.BracedPush"/>). Set from the tick's own
        /// input before the push, on the server and in every replay alike, so a reconcile needn't carry it.
        /// </summary>
        public Vector3 Brace;

        /// <summary>A body standing at <paramref name="root"/> with nothing carried yet.</summary>
        public static BodyMoveState At(Transform root) => new()
        {
            Position = root.position,
            Rotation = root.rotation,
            MovedShare = 1f,
        };
    }

    /// <summary>
    /// The living body's movement step, without the collision: eases the movement toward the input
    /// (<see cref="MovementInertia"/>), turns the body and says how far to move. The owner runs it once per tick on the
    /// tick's delta (body network state Phase 4, P4.1); P4.2 runs the same step on the server and replays it on the owner,
    /// so the same state and input must always give the same result.
    /// </summary>
    public static class BodyMoveStep
    {
        /// <summary>Stops the movement dead, as a collapse does; the coast and the moved share carry on.</summary>
        public static void Stop(ref BodyMoveState state)
        {
            state.Movement = Vector3.zero;
            state.Brace = Vector3.zero;
            state.Inertia = default;
            state.ThrowTurnRate = 0f;
            state.LookTurnRate = 0f;
            state.Drive = default;
            state.Hold = 0f;
        }

        /// <summary>
        /// The server placed the body (<see cref="BodyMover"/>, P4.6): it stands there at rest, with no coast or shove, and
        /// doesn't walk for <paramref name="hold"/> seconds.
        /// </summary>
        public static void Teleport(ref BodyMoveState state, Vector3 position, Quaternion rotation, float hold = 0f)
        {
            Stop(ref state);
            (state.Position, state.Rotation, state.CoastVelocity, state.Shove) = (position, rotation, Vector3.zero, Vector3.zero);
            state.Hold = hold;
        }

        /// <summary>
        /// A body turns to a throw's aim eased over about this long, seconds, no faster than <see cref="ThrowTurnRate"/>,
        /// degrees/s: behind its head and torso, which turn first (<c>ThrowReady</c>).
        /// </summary>
        public const float ThrowTurnSeconds = 0.17f;
        public const float ThrowTurnRate = 600f;

        /// <summary>
        /// A body turns to a held facing (what an interaction acts on: a table it puts something on) eased over about this
        /// long, seconds, no faster than <see cref="HeldTurnRate"/>, degrees/s: quick, as the hand reaches out meanwhile, but
        /// not a snap (the owner, 2026-12-08).
        /// </summary>
        public const float HeldTurnSeconds = 0.15f;
        public const float HeldTurnRate = 600f;

        /// <summary>
        /// A body turns to follow the cursor it looks at eased over about this long, seconds, no faster than
        /// <see cref="LookTurnRate"/>, degrees/s: slower than a throw's turn, which is a snap of intent; this is a body turning
        /// to look.
        /// </summary>
        public const float LookTurnSeconds = 0.28f;
        public const float LookTurnRate = 200f;

        /// <summary>How quickly <see cref="BodyMoveState.MovedShare"/> follows the floor, per second.</summary>
        public const float MovedShareSmoothing = 12f;

        /// <summary>
        /// Eases the movement and turns the body, and returns the step to move, world metres. <paramref name="worldSpeedPerGait"/>
        /// is world m/s per gait unit (stance, gait, health, exertion and gear); <paramref name="combatTurnRate"/> the aim's
        /// slerp rate.
        /// </summary>
        public static Vector3 Plan(ref BodyMoveState state, in BodyMoveInput input, MovementFeel feel, float combatTurnRate,
            float worldSpeedPerGait, float deltaTime)
        {
            state.Movement = input.TurnsWithHeading
                ? MovementInertia.StepTurning(state.Movement, input.Intent, state.Rotation * Vector3.forward, ref state.Inertia, deltaTime, feel,
                    input.Crawls ? feel.CrawlTurnRate : float.PositiveInfinity)
                : MovementInertia.Step(state.Movement, input.Intent, ref state.Inertia, deltaTime, feel);
            Turn(ref state, input, feel, combatTurnRate, deltaTime);
            return state.Movement * (worldSpeedPerGait * deltaTime);
        }

        /// <summary>
        /// The walk <paramref name="intent"/> asks for, m/s: held to <paramref name="gaitCap"/> gait units, as the step holds
        /// it, at <paramref name="worldSpeedPerGait"/>. None when the input doesn't walk.
        /// </summary>
        public static Vector3 BraceFor(Vector3 intent, bool walks, float gaitCap, float worldSpeedPerGait) =>
            walks ? Vector3.ClampMagnitude(new Vector3(intent.x, 0f, intent.z), gaitCap) * worldSpeedPerGait : Vector3.zero;

        /// <summary>Turns the body as <paramref name="input"/> asks; a crawling body no faster than <see cref="MovementFeel.CrawlTurnRate"/>.</summary>
        public static void Turn(ref BodyMoveState state, in BodyMoveInput input, MovementFeel feel, float combatTurnRate, float deltaTime)
        {
            Quaternion before = state.Rotation;
            Face(ref state, input, feel, combatTurnRate, deltaTime);
            if (input.Crawls)
            {
                state.Rotation = Quaternion.RotateTowards(before, state.Rotation, feel.CrawlTurnRate * deltaTime);
            }
        }

        /// <summary>
        /// Turns the body toward a planar <paramref name="heading"/>, no faster than <see cref="MovementFeel.FacingTurnRate"/>;
        /// no heading leaves the way it faces. A walk's is its eased movement, a jetpack's the way the keys steer it.
        /// </summary>
        public static void FaceHeading(ref BodyMoveState state, Vector3 heading, MovementFeel feel, float deltaTime)
        {
            Vector3 flat = new(heading.x, 0f, heading.z);
            if (flat.sqrMagnitude >= 1e-8f)
            {
                state.Rotation = Quaternion.RotateTowards(state.Rotation, Quaternion.LookRotation(flat), feel.FacingTurnRate * deltaTime);
            }
        }

        private static void Face(ref BodyMoveState state, in BodyMoveInput input, MovementFeel feel, float combatTurnRate, float deltaTime)
        {
            if (input.Facing != BodyFacing.Look)
            {
                // Each look starts from rest. The step says so, not the owner, or the server would turn the next one from the
                // speed the last was cut off at and correct the owner.
                state.LookTurnRate = 0f;
            }

            switch (input.Facing)
            {
                case BodyFacing.Movement:
                    FaceHeading(ref state, state.Movement, feel, deltaTime);
                    break;
                case BodyFacing.Aim:
                    state.Rotation = Quaternion.Slerp(state.Rotation, Quaternion.Euler(0f, input.FacingYaw, 0f), deltaTime * combatTurnRate);
                    break;
                case BodyFacing.Throw:
                    if (deltaTime > 0f)
                    {
                        float yaw = Mathf.SmoothDampAngle(state.Rotation.eulerAngles.y, input.FacingYaw, ref state.ThrowTurnRate,
                            ThrowTurnSeconds, ThrowTurnRate, deltaTime);
                        state.Rotation = Quaternion.Euler(0f, yaw, 0f);
                    }

                    break;
                case BodyFacing.Held:
                    if (deltaTime > 0f)
                    {
                        float yaw = Mathf.SmoothDampAngle(state.Rotation.eulerAngles.y, input.FacingYaw, ref state.ThrowTurnRate,
                            HeldTurnSeconds, HeldTurnRate, deltaTime);
                        state.Rotation = Quaternion.Euler(0f, yaw, 0f);
                    }

                    break;
                case BodyFacing.Look:
                    if (deltaTime > 0f)
                    {
                        float yaw = Mathf.SmoothDampAngle(state.Rotation.eulerAngles.y, input.FacingYaw, ref state.LookTurnRate,
                            LookTurnSeconds, LookTurnRate, deltaTime);
                        state.Rotation = Quaternion.Euler(0f, yaw, 0f);
                    }

                    break;
            }
        }

        /// <summary>After the collision move: the share of the planned step the floor let through, smoothed.</summary>
        public static void Settle(ref BodyMoveState state, Vector3 planned, Vector3 made, float deltaTime)
        {
            planned.y = 0f;
            made.y = 0f;
            float asked = planned.sqrMagnitude;
            float share = asked > 1e-10f ? Mathf.Clamp01(Vector3.Dot(made, planned) / asked) : 1f;
            state.MovedShare = Mathf.Lerp(state.MovedShare, share, 1f - Mathf.Exp(-MovedShareSmoothing * deltaTime));
        }

        /// <summary>A whole step without collision, as on open floor: the determinism tests' and the feel tests' walker.</summary>
        public static void StepOpen(ref BodyMoveState state, in BodyMoveInput input, MovementFeel feel, float combatTurnRate,
            float worldSpeedPerGait, float deltaTime)
        {
            Vector3 step = Plan(ref state, input, feel, combatTurnRate, worldSpeedPerGait, deltaTime);
            state.Position += step;
            Settle(ref state, step, step, deltaTime);
        }
    }
}
