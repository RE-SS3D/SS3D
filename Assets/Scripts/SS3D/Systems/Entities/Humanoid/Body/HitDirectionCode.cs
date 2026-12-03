using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// A hit's direction as one replicated byte (procedural humanoid animation, Phase 5, decision 51): which way the hit came
    /// from, relative to the body's facing, in 254 steps about up. 0 means unknown (the body reacts as if hit from the front).
    /// </summary>
    public static class HitDirectionCode
    {
        public const byte Unknown = 0;
        private const int Steps = 254;

        /// <summary>The code for a hit coming from <paramref name="hitFrom"/> at a body standing at <paramref name="bodyPosition"/>.</summary>
        public static byte Encode(Vector3 bodyPosition, Quaternion bodyRotation, Vector3 hitFrom)
        {
            Vector3 toSource = Quaternion.Inverse(bodyRotation) * (hitFrom - bodyPosition);
            toSource.y = 0f;
            if (toSource.sqrMagnitude < 1e-6f)
            {
                return Unknown;
            }

            float yaw = Mathf.Repeat(Mathf.Atan2(toSource.x, toSource.z) * Mathf.Rad2Deg, 360f);
            return (byte)(1 + (Mathf.RoundToInt(yaw / 360f * Steps) % Steps));
        }

        /// <summary>
        /// Which way the hit pushes the body (world, flat, unit: away from where it came from), for a body now facing
        /// <paramref name="bodyRotation"/>. False for <see cref="Unknown"/>.
        /// </summary>
        public static bool TryGetPush(byte code, Quaternion bodyRotation, out Vector3 push)
        {
            push = Vector3.zero;
            if (code == Unknown)
            {
                return false;
            }

            float yaw = (code - 1) * 360f / Steps;
            Vector3 toSource = bodyRotation * (Quaternion.Euler(0f, yaw, 0f) * Vector3.forward);
            toSource.y = 0f;
            push = -toSource.normalized;
            return true;
        }
    }
}
