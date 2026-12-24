using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// The owner's movement input in two bytes, replicated so every peer's procedural body leads its turns and places its
    /// feet where the owner means to go (procedural animation review F6): the planar world direction in 256 steps, and the
    /// speed in steps of 5 cm/s, with one value for a body no one drives.
    /// </summary>
    public static class MovementIntentCode
    {
        /// <summary>No one drives the body: peers follow its path instead.</summary>
        public const ushort None = ushort.MaxValue;
        private const float SpeedStep = 0.05f;
        private const int MaxSpeedSteps = 254;

        public static ushort Encode(Vector3 velocity)
        {
            float speed = new Vector2(velocity.x, velocity.z).magnitude;
            int speedSteps = Mathf.Clamp(Mathf.RoundToInt(speed / SpeedStep), 0, MaxSpeedSteps);
            if (speedSteps == 0)
            {
                return 0;
            }

            float heading = Mathf.Repeat(Mathf.Atan2(velocity.x, velocity.z) / (Mathf.PI * 2f), 1f);
            int direction = Mathf.RoundToInt(heading * 256f) & 0xFF;
            return (ushort)((speedSteps << 8) | direction);
        }

        /// <summary><paramref name="code"/> with its speed kept to <paramref name="maxSpeed"/>, m/s: the server's word on a client's.</summary>
        public static ushort Limit(ushort code, float maxSpeed)
        {
            if (code == None)
            {
                return None;
            }

            int speedSteps = Mathf.Min(code >> 8, Mathf.Clamp(Mathf.RoundToInt(maxSpeed / SpeedStep), 0, MaxSpeedSteps));
            return (ushort)((speedSteps << 8) | (code & 0xFF));
        }

        /// <summary><paramref name="code"/> with its heading turned by <paramref name="degrees"/>, for a body on a moving grid.</summary>
        public static ushort Turn(ushort code, float degrees)
        {
            if (code == None || code == 0)
            {
                return code;
            }

            int direction = ((code & 0xFF) + Mathf.RoundToInt(degrees / 360f * 256f)) & 0xFF;
            return (ushort)((code & 0xFF00) | direction);
        }

        /// <summary>False for <see cref="None"/>; otherwise the intended planar world velocity, m/s.</summary>
        public static bool TryDecode(ushort code, out Vector3 velocity)
        {
            if (code == None)
            {
                velocity = Vector3.zero;
                return false;
            }

            float speed = (code >> 8) * SpeedStep;
            float heading = (code & 0xFF) / 256f * Mathf.PI * 2f;
            velocity = new Vector3(Mathf.Sin(heading) * speed, 0f, Mathf.Cos(heading) * speed);
            return true;
        }
    }
}
