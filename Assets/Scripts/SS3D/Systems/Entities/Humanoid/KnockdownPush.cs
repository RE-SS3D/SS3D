using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// What throws a body over when it is knocked down (the owner's report, 2026-11-29: "hitting with things should be a bit
    /// more impactful, the character takes a while to fall down"). The movement it had carries on, as before; a knockdown from
    /// a hit also throws it away from the hit, the upper body hardest, so it topples at once instead of folding where it
    /// stands. The hit's direction travels with the knockdown as <see cref="HitDirectionCode"/> (<c>Ragdoll</c>'s
    /// <c>_knockdownPush</c>), and whichever peer runs the ragdoll's physics applies it.
    /// </summary>
    public static class KnockdownPush
    {
        /// <summary>Velocity change (m/s) away from the hit for the parts above the hips, and for the hips.</summary>
        public const float UpperBodySpeed = 3.5f;
        public const float HipsSpeed = 1.5f;

        /// <summary>The movement's own push is this many times the movement (gait units).</summary>
        public const float MovementScale = 3f;

        /// <summary>
        /// A shove's topple (the owner, 2026-12-15: "the fall should be quicker, snappier", not far): the push grows with height
        /// up the body to this at the head (m/s), the hips barely move along it and the legs kick back, so the body pivots over
        /// where it stood; extra gravity for a moment (<see cref="ToppleExtraGravity"/>) slams it to the floor.
        /// </summary>
        public const float ToppleTopSpeed = 10.5f;
        public const float ToppleHipsSpeed = 0.45f;
        public const float ToppleFeetSpeed = 3f;

        /// <summary>
        /// For this long after a shove topples it (s), the body falls under this many extra gravities, so it goes over and lands
        /// fast (<see cref="RagdollPush.TickSnap"/>).
        /// </summary>
        public const float ToppleSnapSeconds = 0.5f;
        public const float ToppleExtraGravity = 3f;

        /// <summary>Height above the hips (m) the topple push reaches <see cref="ToppleTopSpeed"/> at.</summary>
        public const float ToppleHeight = 0.7f;

        /// <param name="impact">
        /// Which way the hit pushes (unit, world; null for none). It may point up or down: a hit from above presses the body
        /// into the floor, one from below lifts it.
        /// </param>
        /// <param name="topple">A shove: the push turns the body over in place instead of carrying it (<see cref="ToppleTopSpeed"/>).</param>
        public static void Apply(Transform[] parts, Transform hips, Vector3 movement, Vector3? impact, bool topple = false)
        {
            if (parts == null)
            {
                return;
            }

            Vector3 carried = movement * MovementScale;
            if (carried.sqrMagnitude <= 0.01f && !impact.HasValue)
            {
                return;
            }

            float hipsHeight = hips != null ? hips.position.y : float.NegativeInfinity;
            foreach (Transform part in parts)
            {
                if (part == null || !part.TryGetComponent(out Rigidbody body))
                {
                    continue;
                }

                Vector3 change = carried.sqrMagnitude > 0.01f ? carried : Vector3.zero;
                if (impact.HasValue)
                {
                    change += impact.Value * (topple ? ToppleShare(part, hips, hipsHeight) : HitShare(part, hips, hipsHeight));
                }

                body.AddForce(change, ForceMode.VelocityChange);
            }
        }

        private static float HitShare(Transform part, Transform hips, float hipsHeight) =>
            part == hips ? HipsSpeed : part.position.y > hipsHeight + 0.1f ? UpperBodySpeed : 0f;

        private static float ToppleShare(Transform part, Transform hips, float hipsHeight)
        {
            if (part == hips)
            {
                return ToppleHipsSpeed;
            }

            float above = part.position.y - hipsHeight;
            return above >= 0f
                ? ToppleTopSpeed * Mathf.Clamp01(above / ToppleHeight)
                : -ToppleFeetSpeed * Mathf.Clamp01(-above / ToppleHeight);
        }
    }
}
