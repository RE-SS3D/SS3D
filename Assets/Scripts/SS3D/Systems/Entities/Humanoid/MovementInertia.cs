using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// How a humanoid's movement follows its input (the owner's request, 2026-11-29: "inertia driven, like GTA, not super
    /// snappy"). The vector is in gait units (walk 0.3, run 1.0); world speed and the locomotion blend both follow it. Two ways:
    /// <list type="bullet">
    /// <item><see cref="StepTurning"/>, for a body that faces where it goes (Peaceful): the way it moves turns at a limited rate
    /// and its speed eases on its own, dipping through a sharp turn, so a reversal turns the body round in a short arc
    /// instead of running the movement through zero and spinning it on the spot.</item>
    /// <item><see cref="Step"/>, for a body that strafes (a combat stance) or is pulled along (dragging): a critically damped
    /// spring on the vector, so a reversal slows through zero and comes back, without swinging round in front.</item>
    /// </list>
    /// Both gather speed, carry it into a stop and give the legs time to step into a start.
    /// </summary>
    public static class MovementInertia
    {
        /// <summary>Smooth time speeding up or turning: about 90% of a change within twice this (0.36 s to a run).</summary>
        public const float AccelerationSmoothTime = 0.18f;

        /// <summary>Smooth time slowing down: a stop settles in about 0.25 s, so the body plants rather than slides.</summary>
        public const float DecelerationSmoothTime = 0.12f;

        /// <summary>Gait units of a walk and a run.</summary>
        public const float WalkGait = 0.3f;
        public const float RunGait = 1f;

        /// <summary>A turn of this many degrees or less keeps all its speed (<see cref="MovementFeel.SharpTurnSpeedShare"/>).</summary>
        public const float FreeTurnDegrees = 30f;

        /// <summary>With more than this many degrees still to go, the body brakes at <see cref="MovementFeel.SharpTurnBrakeTime"/>.</summary>
        public const float BrakeTurnDegrees = 60f;

        /// <summary>Below this (gait units) with no input, the body has stopped.</summary>
        private const float RestThreshold = 0.002f;

        /// <summary>Below this (gait units) the body has no way it is going yet: it sets off the way it faces.</summary>
        private const float StillSpeed = 0.01f;

        /// <summary>What carries between steps.</summary>
        public struct State
        {
            /// <summary>The vector spring's rate (<see cref="Step"/>).</summary>
            public Vector3 Rate;

            /// <summary>The speed spring's rate (<see cref="StepTurning"/>).</summary>
            public float SpeedRate;

            /// <summary>The way the heading is turning (-1, 0, +1): a reversal straight back keeps turning the way it started.</summary>
            public float TurnSign;

            /// <summary>How fast the heading is turning, degrees per second (<see cref="StepTurning"/>'s turn spring).</summary>
            public float YawRate;
        }

        /// <summary>
        /// The movement after <paramref name="deltaTime"/>, from <paramref name="current"/> toward <paramref name="target"/>;
        /// <paramref name="velocity"/> carries the spring's rate between calls.
        /// </summary>
        public static Vector3 Step(Vector3 current, Vector3 target, ref Vector3 velocity, float deltaTime,
            float accelerationSmoothTime = AccelerationSmoothTime, float decelerationSmoothTime = DecelerationSmoothTime)
        {
            if (deltaTime <= 0f)
            {
                return current;
            }

            bool slowing = target.sqrMagnitude < current.sqrMagnitude;
            float smoothTime = Mathf.Max(0.001f, slowing ? decelerationSmoothTime : accelerationSmoothTime);
            Vector3 next = Vector3.SmoothDamp(current, target, ref velocity, smoothTime, Mathf.Infinity, deltaTime);
            if (target.sqrMagnitude < 1e-8f && next.sqrMagnitude < RestThreshold * RestThreshold)
            {
                velocity = Vector3.zero;
                return Vector3.zero;
            }

            return next;
        }

        /// <summary>As <see cref="Step(Vector3, Vector3, ref Vector3, float, float, float)"/>, keeping <paramref name="state"/> whole.</summary>
        public static Vector3 Step(Vector3 current, Vector3 target, ref State state, float deltaTime, MovementFeel feel)
        {
            Vector3 next = Step(current, target, ref state.Rate, deltaTime, feel.AccelerationSmoothTime, feel.DecelerationSmoothTime);
            // So a switch to turning carries on from this speed.
            state.SpeedRate = deltaTime > 0f ? (next.magnitude - current.magnitude) / deltaTime : 0f;
            state.TurnSign = 0f;
            state.YawRate = 0f;
            return next;
        }

        /// <summary>
        /// The movement after <paramref name="deltaTime"/> for a body that faces where it goes. Its heading turns toward
        /// <paramref name="target"/> at <see cref="MovementFeel.TurnRateAt"/> its speed, and its speed eases toward the
        /// target's, cut toward <see cref="MovementFeel.SharpTurnSpeedShare"/> by how far it still has to turn (all the way
        /// from <see cref="MovementFeel.FullSlowdownDegrees"/>), braking quickly while the turn is sharp. So a reversal plants
        /// and turns round in a short arc rather than swinging wide. A body not moving yet sets off along
        /// <paramref name="facing"/> and turns from there, as a person turns into a step. The heading turns no faster than
        /// <paramref name="maxTurnRate"/> either, degrees per second (a crawl's, <see cref="MovementFeel.CrawlTurnRate"/>).
        /// </summary>
        public static Vector3 StepTurning(Vector3 current, Vector3 target, Vector3 facing, ref State state, float deltaTime, MovementFeel feel,
            float maxTurnRate = float.PositiveInfinity)
        {
            if (deltaTime <= 0f)
            {
                return current;
            }

            current.y = 0f;
            target.y = 0f;
            facing.y = 0f;
            float speed = current.magnitude;
            float targetSpeed = target.magnitude;
            Vector3 heading = speed > StillSpeed ? current / speed
                : facing.sqrMagnitude > 1e-6f ? facing.normalized
                : targetSpeed > 1e-6f ? target / targetSpeed
                : Vector3.forward;

            bool braking = false;
            if (targetSpeed > 1e-6f)
            {
                float toGo = Vector3.SignedAngle(heading, target, Vector3.up);
                if (Mathf.Abs(toGo) > 179f)
                {
                    // Straight back: either way round is as near, so keep the way it was turning (else turn right).
                    toGo = 180f * (state.TurnSign != 0f ? state.TurnSign : 1f);
                }

                // A spring on the turn, no faster than the turn rate: the body eases into a turn and settles out of it.
                float turnRate = Mathf.Min(feel.TurnRateAt(speed), maxTurnRate);
                float turn = Mathf.SmoothDamp(0f, toGo, ref state.YawRate, Mathf.Max(0.001f, feel.TurnSmoothTime), turnRate, deltaTime);
                heading = Quaternion.AngleAxis(turn, Vector3.up) * heading;
                float left = Mathf.Abs(toGo - turn);
                state.TurnSign = left > 0.5f ? Mathf.Sign(toGo) : 0f;
                float slowdown = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(FreeTurnDegrees, Mathf.Max(FreeTurnDegrees + 1f, feel.FullSlowdownDegrees), left));
                targetSpeed *= Mathf.Lerp(1f, feel.SharpTurnSpeedShare, slowdown);
                braking = left > BrakeTurnDegrees;
            }
            else
            {
                state.TurnSign = 0f;
                state.YawRate = 0f;
            }

            float slowingTime = braking ? feel.SharpTurnBrakeTime : feel.DecelerationSmoothTime;
            float smoothTime = Mathf.Max(0.001f, targetSpeed < speed ? slowingTime : feel.AccelerationSmoothTime);
            speed = Mathf.SmoothDamp(speed, targetSpeed, ref state.SpeedRate, smoothTime, Mathf.Infinity, deltaTime);
            if (targetSpeed < 1e-6f && speed < RestThreshold)
            {
                state = default;
                return Vector3.zero;
            }

            Vector3 next = heading * Mathf.Max(0f, speed);
            // So a switch to the vector spring carries on from this velocity.
            state.Rate = (next - current) / deltaTime;
            return next;
        }
    }
}
