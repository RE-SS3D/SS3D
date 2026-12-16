using SS3D.Systems.Entities.Humanoid;
using UnityEngine;

namespace SS3D.Systems.Entities.Shoving
{
    /// <summary>What a shove does to a body (<see cref="ShoveRules.BodyOutcome"/>).</summary>
    public enum ShoveOutcome
    {
        /// <summary>Pushed about a tile away from the shover.</summary>
        Push,

        /// <summary>Something solid was right behind it: knocked down where it stands, toppling away from the shover.</summary>
        KnockDown,

        /// <summary>Already on the floor: pushed along it, and what its selected hand holds falls.</summary>
        PushAndDisarm,
    }

    /// <summary>
    /// The shove (/tg/ <c>/mob/living/proc/disarm</c>, catalog U33): F, in Help or Harm, pushes a body, a loose item or unbolted
    /// furniture about a tile away from the shover. A standing body with something solid right behind it (a wall, a
    /// table, another body) is knocked down instead; a body already on the floor lets go of what its selected hand holds.
    /// Pure, so EditMode tests it (<c>ShoveRulesTests</c>).
    /// </summary>
    public static class ShoveRules
    {
        /// <summary>How far a shove carries what it pushes: a tile, as /tg/'s shove moves its target one turf.</summary>
        public const float Distance = 1f;

        /// <summary>
        /// How quickly a shoved body or slid piece of furniture slows, per second: the body's movement step decays a shove
        /// at this rate (<see cref="BodyPushStep.ShoveDecayRate"/>), and the furniture slide copies it.
        /// </summary>
        public const float DecayRate = BodyPushStep.ShoveDecayRate;

        /// <summary>The starting speed that carries a body or a piece of furniture <see cref="Distance"/> as it slows.</summary>
        public const float Speed = Distance * DecayRate;

        /// <summary>
        /// A shove that leaves a standing body on its feet carries it this share of <see cref="Distance"/> (the owner,
        /// 2026-12-15: half of three quarters of a full shove).
        /// </summary>
        public const float BodyPushShare = 0.375f;

        /// <summary>A slide below this speed has stopped (m/s).</summary>
        public const float RestSpeed = 0.1f;

        /// <summary>Velocity change for the bones of a body lying as a ragdoll: enough to roll it along, not throw it.</summary>
        public const float RagdollSpeed = 2f;

        /// <summary>/tg/'s <c>SHOVE_KNOCKDOWN_SOLID</c>: shoved into something solid, the target is down this long.</summary>
        public const float KnockdownSeconds = 2f;

        /// <summary>
        /// /tg/'s melee click cooldown (<c>CLICK_CD_MELEE</c>, 0.8 s). It runs on the hand's melee recovery, so a shove and
        /// a punch wait for each other.
        /// </summary>
        public const float RecoverySeconds = 0.8f;

        /// <summary>A shoved item's velocity change at 1 kg or less; a heavier item goes slower (<see cref="ItemSpeed"/>).</summary>
        public const float ItemSpeedAtOneKilogram = 3f;

        /// <summary>A shoved item hops a little, so it skids instead of digging into the floor.</summary>
        public const float ItemLift = 0.3f;

        /// <summary>
        /// The way a shove pushes: from the shover to the target, flat on the deck. A target right on top of the shover is
        /// pushed the way the shover faces.
        /// </summary>
        public static Vector3 Direction(Vector3 shover, Vector3 target, Vector3 shoverForward)
        {
            Vector3 away = target - shover;
            away.y = 0f;
            if (away.sqrMagnitude > 0.0001f)
            {
                return away.normalized;
            }

            shoverForward.y = 0f;
            return shoverForward.sqrMagnitude > 0.0001f ? shoverForward.normalized : Vector3.forward;
        }

        /// <summary>
        /// /tg/'s order: a body already on the floor is pushed along it and drops what it holds; a standing one that
        /// can't move (<paramref name="blocked"/>) falls; any other is pushed.
        /// </summary>
        public static ShoveOutcome BodyOutcome(bool lying, bool blocked)
        {
            if (lying)
            {
                return ShoveOutcome.PushAndDisarm;
            }

            return blocked ? ShoveOutcome.KnockDown : ShoveOutcome.Push;
        }

        /// <summary>
        /// Whether something found <paramref name="hitDistance"/> along the shove stops the body: anything within the
        /// <see cref="Distance"/> the shove would carry it.
        /// </summary>
        public static bool IsBlocked(bool hit, float hitDistance) => hit && hitDistance < Distance;

        /// <summary>A shoved item's velocity change: <see cref="ItemSpeedAtOneKilogram"/> divided by its mass above 1 kg.</summary>
        public static float ItemSpeed(float mass) => ItemSpeedAtOneKilogram / Mathf.Max(1f, mass);

        /// <summary>
        /// One step of a furniture slide: how far it moves this step, and its speed after (slowing at
        /// <see cref="DecayRate"/>, or <paramref name="decayRate"/> when given, and stopped below <see cref="RestSpeed"/>).
        /// </summary>
        public static Vector3 SlideStep(ref Vector3 velocity, float seconds, float decayRate = DecayRate)
        {
            if (seconds <= 0f || velocity.sqrMagnitude < RestSpeed * RestSpeed)
            {
                velocity = Vector3.zero;
                return Vector3.zero;
            }

            Vector3 step = velocity * seconds;
            velocity *= Mathf.Exp(-decayRate * seconds);
            if (velocity.sqrMagnitude < RestSpeed * RestSpeed)
            {
                velocity = Vector3.zero;
            }

            return step;
        }
    }
}
