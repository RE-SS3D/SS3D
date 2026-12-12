using System;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>Scripted movement for the viewer. Each one exercises one part of the gait.</summary>
    public enum ViewerProgram
    {
        /// <summary>WASD relative to the camera, Shift runs, Tab strafes.</summary>
        Manual = 0,
        /// <summary>Walks the course end to end and back: ramp, stairs down, stairs up, ramp down.</summary>
        WalkCourse = 1,
        RunCourse = 2,
        /// <summary>Strafes a square facing one way: side, back and diagonal steps.</summary>
        StrafeBox = 3,
        /// <summary>Walks and stops, to show starts, stops and the settle steps after them.</summary>
        StartStop = 4,
        /// <summary>Stands and turns 90° at a time, to show the correction steps.</summary>
        TurnInPlace = 5,
        /// <summary>Walks a circle, to show lean into the turn.</summary>
        Circle = 6,
        /// <summary>Stands while the aim target sweeps round and up and down (pick a combat stance and Sweep aim).</summary>
        AimSweep = 7,
    }

    /// <summary>
    /// The viewer's stand-in for <c>HumanoidController</c>: moves a lane-relative root with the game's speeds,
    /// ramp times and turn rates, and reports the Animator parameters the game would publish. Both bodies in the
    /// viewer follow the same driver, one per lane.
    /// </summary>
    [Serializable]
    public sealed class ViewerLocomotionDriver
    {
        /// <summary>Gait units the game uses (TargetMovement magnitude).</summary>
        public const float WalkGait = 0.3f;
        public const float RunGait = 1f;

        [Tooltip("HumanoidController._movementSpeed on Human.prefab.")]
        public float MovementSpeed = 5f;
        public float PeacefulRunFactor = 0.8f;
        public float CombatWalkFactor = 0.7f;
        public float CombatRunFactor = 0.5f;
        /// <summary>The game's movement spring (<see cref="MovementInertia"/>), as the controller uses it.</summary>
        public MovementFeel Feel = new();

        /// <summary>Where the input means the body to go, planar world m/s (as <c>HumanoidController.IntendedVelocity</c>).</summary>
        public Vector3 IntendedVelocity { get; private set; }
        private MovementInertia.State _movementState;
        [Tooltip("Peaceful turn toward movement, per second (Slerp rate).")]
        public float FacingTurnRate = 15f;
        [Tooltip("Strafing turn toward the facing yaw, per second (Slerp rate).")]
        public float CombatTurnRate = 3.5f;
        public float TurnVelocityScale = 4f;

        /// <summary>Health's movement multiplier (an injured leg, shock): scales the world speed, not the gait units.</summary>
        [NonSerialized] public float SpeedMultiplier = 1f;

        /// <summary>The controller is off (a Downed body falling, blending or getting up): no movement, no turning.</summary>
        [NonSerialized] public bool Frozen;

        /// <summary>Downed, lying: it turns no faster than the game's <see cref="MovementFeel.CrawlTurnRate"/>, every way.</summary>
        [NonSerialized] public bool Crawls;

        private float _programTime;
        private int _waypoint;
        private float _turnTarget;
        private float _heldFacingYaw;
        private float _heldFacingSeconds;
        private float _heldTurnRate;

        /// <summary>Root position relative to the lane origin.</summary>
        public Vector3 Position { get; set; } = new(0f, 0f, 2f);
        public float Yaw { get; set; }
        /// <summary>Eased movement in gait units (walk 0.3, run 1.0), world planar.</summary>
        public Vector3 TargetMovement { get; private set; }
        public Vector3 Velocity { get; private set; }
        public bool Strafing { get; private set; }
        public float Turn { get; private set; }

        /// <summary>The program or the keys ask to move this frame (the game's <c>HasMovementInput</c>).</summary>
        public bool HasMovementInput { get; private set; }

        /// <summary>A held facing (a throw's) still overrides the facing, as <c>HumanoidController.IsFacingHeld</c>.</summary>
        public bool IsFacingHeld => _heldFacingSeconds > 0f;

        /// <summary>Animator VelX/VelZ, body-local gait units, as <c>PublishLocomotionVelocity</c> sends them.</summary>
        public Vector2 LocalGait { get; private set; }

        public void ResetProgram()
        {
            _programTime = 0f;
            _waypoint = 0;
            _turnTarget = Yaw;
            _heldFacingSeconds = 0f;
        }

        /// <summary>
        /// As <c>HumanoidController.HoldFacing</c>: turns the body to <paramref name="yaw"/>, quickly but eased
        /// (<see cref="BodyMoveStep.HeldTurnSeconds"/>), and keeps it there for <paramref name="seconds"/> while it stands or
        /// strafes; walking in Peaceful ends the hold.
        /// </summary>
        public void HoldFacing(float yaw, float seconds)
        {
            if (_heldFacingSeconds <= 0f)
            {
                _heldTurnRate = 0f;
            }

            _heldFacingYaw = yaw;
            _heldFacingSeconds = Mathf.Max(0f, seconds);
        }

        /// <summary>
        /// Advances one frame of <paramref name="program"/>; <paramref name="manualInput"/> is used by Manual only. With
        /// <paramref name="combatFacingYaw"/> the body is in a combat stance aiming that way: it strafes, turning toward it
        /// at the combat rate, as <c>HumanoidController</c> faces the mouse in combat.
        /// </summary>
        public void Tick(ViewerProgram program, Vector2 manualInput, bool run, bool manualStrafe, float manualFacingYaw, float? combatFacingYaw, float dt)
        {
            if (Frozen)
            {
                TargetMovement = Vector3.zero;
                IntendedVelocity = Vector3.zero;
                _movementState = default;
                Velocity = Vector3.zero;
                LocalGait = Vector2.zero;
                Turn = 0f;
                HasMovementInput = false;
                return;
            }

            _programTime += dt;
            Vector2 input = Vector2.zero;
            bool strafe = false;
            float facing = Yaw;
            bool turnInPlace = false;

            switch (program)
            {
                case ViewerProgram.Manual:
                    input = manualInput;
                    strafe = manualStrafe;
                    facing = manualFacingYaw;
                    break;
                case ViewerProgram.WalkCourse:
                case ViewerProgram.RunCourse:
                    run = program == ViewerProgram.RunCourse;
                    input = FollowWaypoints(new[] { new Vector2(0f, 2f), new Vector2(0f, 31f) }, 0.6f);
                    break;
                case ViewerProgram.StrafeBox:
                    strafe = true;
                    facing = 0f;
                    input = FollowWaypoints(
                        new[] { new Vector2(-0.8f, 1.5f), new Vector2(0.8f, 1.5f), new Vector2(0.8f, 4.5f), new Vector2(-0.8f, 4.5f), new Vector2(0.8f, 1.5f) },
                        0.15f);
                    break;
                case ViewerProgram.StartStop:
                {
                    float cycle = Mathf.Repeat(_programTime, 5.6f);
                    float direction = Mathf.Repeat(_programTime, 11.2f) < 5.6f ? 1f : -1f;
                    input = cycle < 2f ? new Vector2(0f, direction) : Vector2.zero;
                    break;
                }
                case ViewerProgram.TurnInPlace:
                    turnInPlace = true;
                    if (_programTime > 1.6f)
                    {
                        _programTime = 0f;
                        _turnTarget += 90f;
                    }

                    facing = _turnTarget;
                    break;
                case ViewerProgram.AimSweep:
                    break;
                case ViewerProgram.Circle:
                {
                    Vector2 centre = new(0f, 4f);
                    Vector2 offset = new Vector2(Position.x, Position.z) - centre;
                    Vector2 tangent = new(offset.y, -offset.x);
                    float radiusError = offset.magnitude - 2.2f;
                    input = (tangent.normalized - (offset.normalized * Mathf.Clamp(radiusError, -1f, 1f))).normalized;
                    break;
                }
            }

            if (combatFacingYaw.HasValue)
            {
                strafe = true;
                turnInPlace = false;
                facing = combatFacingYaw.Value;
            }

            Move(input, run, strafe, facing, turnInPlace, dt);
        }

        private Vector2 FollowWaypoints(Vector2[] points, float tolerance)
        {
            Vector2 here = new(Position.x, Position.z);
            Vector2 target = points[_waypoint % points.Length];
            if (Vector2.Distance(here, target) < tolerance)
            {
                _waypoint++;
                target = points[_waypoint % points.Length];
            }

            Vector2 toTarget = target - here;
            return toTarget.sqrMagnitude > 0.0001f ? toTarget.normalized : Vector2.zero;
        }

        private void Move(Vector2 input, bool run, bool strafe, float facingYaw, bool turnInPlace, float dt)
        {
            Strafing = strafe;
            HasMovementInput = input.sqrMagnitude > 0.0001f;
            float gait = input.sqrMagnitude > 0.0001f ? (run ? RunGait : WalkGait) : 0f;
            Vector2 direction = input.sqrMagnitude > 0.0001f ? input.normalized : Vector2.zero;
            Vector3 newTarget = new Vector3(direction.x, 0f, direction.y) * gait;

            // As HumanoidLivingController: facing where it goes, the movement turns with its heading; strafing, it does not.
            bool turnsWithHeading = !strafe && !turnInPlace && _heldFacingSeconds <= 0f;
            TargetMovement = turnsWithHeading
                ? MovementInertia.StepTurning(TargetMovement, newTarget, Quaternion.Euler(0f, Yaw, 0f) * Vector3.forward, ref _movementState, dt, Feel,
                    Crawls ? Feel.CrawlTurnRate : float.PositiveInfinity)
                : MovementInertia.Step(TargetMovement, newTarget, ref _movementState, dt, Feel);

            float factor = strafe ? (run ? CombatRunFactor : CombatWalkFactor) : (run ? PeacefulRunFactor : 1f);
            Velocity = TargetMovement * (MovementSpeed * factor * SpeedMultiplier);
            IntendedVelocity = newTarget * (MovementSpeed * factor * SpeedMultiplier);
            Position += Velocity * dt;

            float previousYaw = Yaw;
            Quaternion current = Quaternion.Euler(0f, Yaw, 0f);
            if (_heldFacingSeconds > 0f && !strafe && TargetMovement.sqrMagnitude > 0.0001f)
            {
                // Walking in Peaceful turns the body to its movement and ends the hold.
                _heldFacingSeconds = 0f;
            }

            if (_heldFacingSeconds > 0f)
            {
                _heldFacingSeconds -= dt;
                Yaw = Mathf.SmoothDampAngle(Yaw, _heldFacingYaw, ref _heldTurnRate, BodyMoveStep.HeldTurnSeconds, BodyMoveStep.HeldTurnRate, dt);
            }
            else if (strafe)
            {
                Yaw = Quaternion.Slerp(current, Quaternion.Euler(0f, facingYaw, 0f), dt * CombatTurnRate).eulerAngles.y;
            }
            else if (turnInPlace)
            {
                Yaw = Quaternion.Slerp(current, Quaternion.Euler(0f, facingYaw, 0f), dt * FacingTurnRate * 0.5f).eulerAngles.y;
            }
            else if (TargetMovement.sqrMagnitude > 0.0001f)
            {
                Yaw = Quaternion.RotateTowards(current, Quaternion.LookRotation(TargetMovement), Feel.FacingTurnRate * dt).eulerAngles.y;
            }

            if (Crawls)
            {
                Yaw = Quaternion.RotateTowards(current, Quaternion.Euler(0f, Yaw, 0f), Feel.CrawlTurnRate * dt).eulerAngles.y;
            }

            float magnitude = TargetMovement.magnitude;
            if (magnitude > 0.01f && strafe)
            {
                Vector3 local = Quaternion.Inverse(Quaternion.Euler(0f, Yaw, 0f)) * TargetMovement.normalized;
                LocalGait = new Vector2(local.x, local.z) * magnitude;
            }
            else
            {
                LocalGait = new Vector2(0f, magnitude > 0.01f ? magnitude : 0f);
            }

            Turn = Mathf.Clamp(Mathf.DeltaAngle(previousYaw, Yaw) / Mathf.Max(0.01f, TurnVelocityScale), -1f, 1f);
        }
    }
}
