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
        public const float SprayPush = 3.5f;

        /// <summary>The fastest sprays add up to, m/s.</summary>
        public const float MaxGlide = 6f;

        /// <summary>
        /// How quickly a push on a rolling seat dies away, per second: the wheels let it glide on, where a standing body's
        /// shove stops in a fifth of a second (<c>BodyPushStep.ShoveDecayRate</c>). With <see cref="SprayPush"/> a hard kick
        /// that carries about three metres, most of it in the first second (owner, 2026-12-15: punchier).
        /// </summary>
        public const float GlideDecayRate = 1.2f;

        /// <summary>
        /// A shove sets a rolling seat spinning, degrees a second: the wheeled base at the first, the seat swivelling on top of it
        /// at the second more; both coast down on <see cref="SpinFriction"/>. A spray on a sitter kicks their seat round at the
        /// third, whatever way it is aimed.
        /// </summary>
        public const float ShoveBaseSpin = 260f;
        public const float ShoveSwivelSpin = 380f;
        public const float SpraySpin = 320f;

        /// <summary>How much of two seats' closing speed comes back out of a bump (0 stops dead, 1 bounces fully).</summary>
        public const float BumpRestitution = 0.85f;

        /// <summary>Spin a bump gives, degrees a second per m/s of kick and sideways graze, up to <see cref="BumpMaxSpin"/>.</summary>
        public const float BumpSpinPerSpeed = 260f;
        public const float BumpMaxSpin = 720f;

        /// <summary>
        /// A bump's chaos (owner, 2026-12-15: "a bit more chaotic"): its kick turned off line by up to this many degrees either
        /// way, and its strength and spin scaled within these ranges; a spin turns the other way one bump in four.
        /// </summary>
        public const float BumpScatterDegrees = 25f;
        public const float BumpKickMin = 0.85f;
        public const float BumpKickMax = 1.3f;
        public const float BumpSpinMin = 0.7f;
        public const float BumpSpinMax = 1.6f;

        /// <summary>
        /// An empty seat's slide and spin after a bump or a shove die away at these, per second and degrees a second per second:
        /// slower than a sitter's, so loose chairs take a while to settle.
        /// </summary>
        public const float LooseGlideDecayRate = 0.6f;

        /// <summary>
        /// A chair shoved with F starts at this speed, m/s, and slows at this rate, per second: about the shove's tile and a
        /// little more, but at half a shoved body's speed (owner, 2026-12-15: shoved chairs moved a bit too quickly).
        /// </summary>
        public const float ShoveSpeed = 2.6f;
        public const float ShoveDecayRate = 2.2f;

        /// <summary>
        /// Shoved with F in a rolling seat, the sitter (and the seat under them) goes off at this, m/s, gliding down on
        /// <see cref="GlideDecayRate"/> (about two metres) and spinning (<see cref="ShoveSwivelSpin"/>), flopping in it.
        /// </summary>
        public const float SitterShoveSpeed = 2.2f;
        public const float LooseSpinFriction = 90f;

        /// <summary>
        /// One seat running into another (<c>SeatBump</c>), as equal masses with some bounce: the kick and the spin a bump at
        /// <paramref name="closing"/> m/s along <paramref name="normal"/> (from the seat that hit toward the one it hit) gives
        /// the one hit; the one that hit takes the kick back. <paramref name="graze"/> is how fast they slid past sideways.
        /// </summary>
        public static (Vector3 Kick, float Spin) Bump(Vector3 normal, float closing, float graze)
        {
            float kick = closing * (1f + BumpRestitution) * 0.5f;
            return (normal * kick, Mathf.Min(BumpSpinPerSpeed * (kick + graze), BumpMaxSpin));
        }

        /// <summary>
        /// Which way a push spins a seat facing <paramref name="forward"/>: from the side it turns the way it is pushed, straight
        /// on or from behind it still turns (+1 or -1), harder the more it comes from the side (0.4 to 1).
        /// </summary>
        public static float SpinFromPush(Vector3 forward, Vector3 push)
        {
            float side = Vector3.Cross(new Vector3(forward.x, 0f, forward.z).normalized, new Vector3(push.x, 0f, push.z).normalized).y;
            return (side >= 0f ? 1f : -1f) * Mathf.Lerp(0.4f, 1f, Mathf.Abs(side));
        }

        /// <summary>The fastest a seat spins, degrees a second.</summary>
        public const float SpinMaxRate = 540f;

        /// <summary>How fast a held direction speeds the spin up or slows it toward that direction, degrees a second squared.</summary>
        public const float SpinAcceleration = 1080f;

        /// <summary>How fast a spin nobody holds dies away, degrees a second squared: let go early and the seat coasts round.</summary>
        public const float SpinFriction = 180f;

        /// <summary>The spin a held direction asks for per degree still to turn, a second: it settles on the direction without passing it.</summary>
        public const float SpinSettleGain = 4f;

        /// <summary>
        /// The sitter spins the seat: a fixed (not rolling) seat that turns (<paramref name="turningSeat"/>: a chair, not a
        /// booth), once the sitter has finished sitting down.
        /// </summary>
        public static bool Spins(SeatPhase phase, bool rollingSeat, bool turningSeat = true) =>
            turningSeat && !rollingSeat && phase == SeatPhase.Seated;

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
