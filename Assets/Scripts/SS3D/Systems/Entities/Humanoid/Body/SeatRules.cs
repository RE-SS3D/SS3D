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

        /// <summary>A seat turns in steps of this many degrees toward a held move key (owner, 2026-12-15; /tg/'s <c>handle_rotation</c>).</summary>
        public const float TurnStepDegrees = 45f;

        /// <summary>How fast a seat turns to the new step, degrees a second.</summary>
        public const float TurnRate = 300f;

        /// <summary>How far from the seat's spot the body steps off when it gets up, metres.</summary>
        public const float ExitDistance = 0.6f;

        /// <summary>A standing body sits when the seat is free and in reach.</summary>
        public static bool MaySit(BodyState state, SeatPhase phase, Vector3 body, Vector3 seat)
        {
            return state == BodyState.Locomotion && phase == SeatPhase.Empty && PlanarDistance(body, seat) <= SitReach;
        }

        /// <summary>Only a body that has finished sitting down gets up; one still lowering finishes first.</summary>
        public static bool MayStand(SeatPhase phase) => phase == SeatPhase.Seated;

        /// <summary>A move key turns the seat only once its sitter is down.</summary>
        public static bool MayTurn(SeatPhase phase) => phase == SeatPhase.Seated;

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

        /// <summary>The yaw a move key turns the seat to: the move's direction, to the nearest <see cref="TurnStepDegrees"/>.</summary>
        public static float StepYaw(Vector3 worldMove)
        {
            float yaw = Mathf.Atan2(worldMove.x, worldMove.z) * Mathf.Rad2Deg;
            return Mathf.Repeat(Mathf.Round(yaw / TurnStepDegrees) * TurnStepDegrees, 360f);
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
