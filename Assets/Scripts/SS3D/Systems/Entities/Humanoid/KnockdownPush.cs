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

        public static void Apply(Transform[] parts, Transform hips, Quaternion bodyRotation, Vector3 movement, byte hitDirection)
        {
            if (parts == null)
            {
                return;
            }

            Vector3 carried = movement * MovementScale;
            bool hit = HitDirectionCode.TryGetPush(hitDirection, bodyRotation, out Vector3 away);
            if (carried.sqrMagnitude <= 0.01f && !hit)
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
                if (hit)
                {
                    float share = part == hips ? HipsSpeed : part.position.y > hipsHeight + 0.1f ? UpperBodySpeed : 0f;
                    change += away * share;
                }

                body.AddForce(change, ForceMode.VelocityChange);
            }
        }
    }
}
