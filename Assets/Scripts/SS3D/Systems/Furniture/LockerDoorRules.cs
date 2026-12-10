using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// How a locker's door swings and how a body pushes it. Pure, so EditMode can test it. Angles are degrees about the
    /// hinge: 0 is shut, growing as the door opens.
    /// </summary>
    public static class LockerDoorRules
    {
        public const float OpenAngle = 130f;

        /// <summary>The hinge's stop: the door never swings further than this.</summary>
        public const float MaxAngle = 165f;

        /// <summary>A body that pushes the open door below this lets it fall shut.</summary>
        public const float PushedShutAngle = 70f;

        /// <summary>The push an opening hand gives the door, degrees per second.</summary>
        public const float OpeningSpeed = 420f;

        private const float SettledAngle = 0.15f;
        private const float SettledSpeed = 3f;

        private const float OpenStiffness = 15f;
        private const float OpenDamping = 0.62f;
        private const float WiggleDamping = 0.17f;
        private const float WiggleRange = 20f;
        private const float ShutStiffness = 13f;
        private const float ShutDamping = 0.3f;
        private const float FrameBounce = 0.3f;

        /// <summary>The spring's integration step, seconds: short, so a slow frame can't blow it up.</summary>
        private const float MaxStep = 1f / 240f;

        /// <summary>
        /// Swings the door for <paramref name="seconds"/>: open, it rushes toward <see cref="OpenAngle"/> and wiggles there;
        /// shutting, it slams on its frame and bounces a little. Returns the speed it hit the frame with, 0 if it didn't.
        /// </summary>
        public static float Swing(bool open, ref float angle, ref float speed, float seconds)
        {
            float slam = 0f;
            while (seconds > 0f)
            {
                float step = Mathf.Min(seconds, MaxStep);
                seconds -= step;

                float away = open ? angle - OpenAngle : angle;
                float stiffness = open ? OpenStiffness : ShutStiffness;
                float damping = !open ? ShutDamping : Mathf.Abs(away) < WiggleRange ? WiggleDamping : OpenDamping;
                speed -= ((stiffness * stiffness * away) + (2f * damping * stiffness * speed)) * step;
                angle += speed * step;

                if (angle < 0f)
                {
                    slam = Mathf.Max(slam, -speed);
                    angle = 0f;
                    speed = Mathf.Abs(speed) * FrameBounce;
                }
                else if (angle > MaxAngle)
                {
                    angle = MaxAngle;
                    speed = -Mathf.Abs(speed) * FrameBounce;
                }
            }

            return slam;
        }

        public static bool IsSettled(bool open, float angle, float speed) =>
            Mathf.Abs(angle - (open ? OpenAngle : 0f)) < SettledAngle && Mathf.Abs(speed) < SettledSpeed;

        /// <summary>
        /// Where a body stands around the hinge, in the door's own angle (a door at this angle would point at the body), from
        /// -60 to 300. <paramref name="fromHinge"/> is in the locker's axes: shut, the door points along -X, and it opens
        /// toward +Z.
        /// </summary>
        public static float Bearing(Vector3 fromHinge)
        {
            float bearing = Mathf.Atan2(fromHinge.z, -fromHinge.x) * Mathf.Rad2Deg;
            return bearing < -60f ? bearing + 360f : bearing;
        }

        /// <summary>
        /// How close, in degrees, a door <paramref name="length"/> long can come to the bearing of a round body of
        /// <paramref name="radius"/> whose middle is <paramref name="distance"/> from the hinge. False when it swings clear.
        /// </summary>
        public static bool TryGetClearance(float distance, float radius, float length, out float degrees)
        {
            degrees = 0f;
            if (distance >= length + radius)
            {
                return false;
            }

            if (distance <= radius)
            {
                degrees = 90f;
                return true;
            }

            bool touchesTip = distance * distance > (length * length) + (radius * radius);
            float radians = touchesTip
                ? Mathf.Acos(((length * length) + (distance * distance) - (radius * radius)) / (2f * length * distance))
                : Mathf.Asin(radius / distance);
            degrees = radians * Mathf.Rad2Deg;
            return true;
        }
    }
}
