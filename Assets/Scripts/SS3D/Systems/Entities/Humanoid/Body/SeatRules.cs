using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// The rules for sitting (catalog U23; /tg/ <c>buckle_mob</c>, <c>/obj/structure/chair</c>), pure so EditMode can test them.
    /// The server applies them (<see cref="BodySeating"/>); the menu asks them too, so Sit is only offered when it would work.
    /// </summary>
    public static class SeatRules
    {
        /// <summary>The farthest a standing body may be from a seat's spot to sit on it, metres, along the floor.</summary>
        public const float SitReach = 1.5f;

        /// <summary>How long sitting down takes: the body turns, lowers and settles (owner, 2026-12-15: animated, never snapped).</summary>
        public const float SitDownSeconds = 0.8f;

        /// <summary>How long getting up takes: lean forward, push up, step off.</summary>
        public const float GetUpSeconds = 0.7f;

        /// <summary>How long the run key (Space) is held to stand up; a tap doesn't (owner, 2026-12-15).</summary>
        public const float HoldToStandSeconds = 0.35f;

        /// <summary>How far from the seat's spot the body steps off when it gets up, metres.</summary>
        public const float ExitDistance = 0.6f;

        /// <summary>A standing body sits when the seat is free and in reach.</summary>
        public static bool MaySit(BodyState state, SeatPhase phase, Vector3 body, Vector3 seat)
        {
            return state == BodyState.Locomotion && phase == SeatPhase.Empty && PlanarDistance(body, seat) <= SitReach;
        }

        /// <summary>Only a body that has finished sitting down gets up; one still lowering finishes first.</summary>
        public static bool MayStand(SeatPhase phase) => phase == SeatPhase.Seated;

        /// <summary>
        /// A rolling seat (an office chair) moves on the move keys with its sitter, at this share of the walk, and never runs: the
        /// run key stands up (owner, 2026-12-15; /tg/ office chairs move only when pushed, recorded as a departure).
        /// </summary>
        public const float RollSpeedFactor = 0.6f;

        /// <summary>A fire extinguisher's spray pushes a rolling seat's sitter back this fast, m/s, each spray (/tg/ <c>newtonian_move</c> on an office chair).</summary>
        public const float SprayPush = 1.6f;

        /// <summary>The fastest sprays add up to, m/s.</summary>
        public const float MaxGlide = 4f;

        /// <summary>
        /// How quickly a push on a rolling seat dies away, per second: the wheels let it glide on, where a standing body's
        /// shove stops in a fifth of a second (<c>BodyPushStep.ShoveDecayRate</c>).
        /// </summary>
        public const float GlideDecayRate = 0.8f;

        /// <summary>The fastest a seat spins, degrees a second.</summary>
        public const float SpinMaxRate = 540f;

        /// <summary>How fast a held direction speeds the spin up or slows it toward that direction, degrees a second squared.</summary>
        public const float SpinAcceleration = 1080f;

        /// <summary>How fast a spin nobody holds dies away, degrees a second squared: let go early and the seat coasts round.</summary>
        public const float SpinFriction = 180f;

        /// <summary>The spin a held direction asks for per degree still to turn, a second: it settles on the direction without passing it.</summary>
        public const float SpinSettleGain = 4f;

        /// <summary>The sitter spins the seat: a fixed (not rolling) seat, once the sitter has finished sitting down.</summary>
        public static bool Spins(SeatPhase phase, bool rollingSeat) => !rollingSeat && phase == SeatPhase.Seated;

        /// <summary>
        /// One step of a seat's spin (owner, 2026-12-15): a held direction (a move key, the look) turns the seat toward it and
        /// settles there; with none held the spin carries on and dies away (<see cref="SpinFriction"/>), so letting go part way
        /// spins the seat round. Returns the new yaw, degrees; <paramref name="rate"/> is the spin, degrees a second.
        /// </summary>
        public static float Spin(float yaw, ref float rate, bool held, float heldYaw, float deltaTime)
        {
            if (held)
            {
                float left = Mathf.DeltaAngle(yaw, heldYaw);
                float wanted = Mathf.Clamp(left * SpinSettleGain, -SpinMaxRate, SpinMaxRate);
                rate = Mathf.MoveTowards(rate, wanted, SpinAcceleration * deltaTime);
                if (Mathf.Abs(left) < 0.5f && Mathf.Abs(rate) < 10f)
                {
                    rate = 0f;
                    return Mathf.Repeat(heldYaw, 360f);
                }
            }
            else
            {
                rate = Mathf.MoveTowards(rate, 0f, SpinFriction * deltaTime);
            }

            return Mathf.Repeat(yaw + (rate * deltaTime), 360f);
        }

        /// <summary>The sitter rolls the seat: it rolls, and the sitter has finished sitting down.</summary>
        public static bool Rolls(SeatPhase phase, bool rollingSeat) => rollingSeat && phase == SeatPhase.Seated;

        /// <summary>How far through a phase that started <paramref name="elapsed"/> seconds ago, 0–1; a seated or empty seat is through.</summary>
        public static float Progress(SeatPhase phase, float elapsed)
        {
            float length = phase switch
            {
                SeatPhase.SittingDown => SitDownSeconds,
                SeatPhase.GettingUp => GetUpSeconds,
                _ => 0f,
            };

            return length <= 0f ? 1f : Mathf.Clamp01(elapsed / length);
        }

        /// <summary>
        /// Where the body steps off to, best first: ahead of the seat, then either side, then behind it. The caller takes the
        /// first that is free.
        /// </summary>
        public static Vector3[] ExitSpots(Vector3 seat, Vector3 forward, Vector3 right)
        {
            forward.y = 0f;
            right.y = 0f;
            forward = forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward;
            right = right.sqrMagnitude > 1e-6f ? right.normalized : Vector3.right;
            return new[]
            {
                seat + (forward * ExitDistance),
                seat - (right * ExitDistance),
                seat + (right * ExitDistance),
                seat - (forward * ExitDistance),
            };
        }

        private static float PlanarDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }
    }
}
