using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Evacuation
{
    /// <summary>
    /// How far the shuttle is from its place at the dock, straight out from it, by the clock (<c>round-end.md</c> §3), and
    /// what its engines do there. It drops out of hyperspace in front of the dock and comes in, slowing down, to a standoff the
    /// dock draws it in from. It leaves the way it came: backs off slowly, stops, charges its engines and jumps. Pure C#.
    /// </summary>
    public static class EvacShuttleRoute
    {
        /// <summary>Where the dock takes over (metres out).</summary>
        public const float StandOff = 1.5f;

        /// <summary>Its speed there (metres a second).</summary>
        public const float DockingSpeed = 1f;

        /// <summary>Where it is while in hyperspace: out of sight of the station (metres out).</summary>
        public const float FarDistance = 270f;

        /// <summary>How long before the dock takes over it drops out of hyperspace.</summary>
        public const float ApproachSeconds = 8f;

        /// <summary>How long before CentCom it does: the length of that sound, so the round's end doesn't talk over it.</summary>
        public const float CentComSeconds = 6f;

        private const float Acceleration = 0.5f;

        /// <summary>The fastest it backs off from the dock.</summary>
        private const float BackingSpeed = 1.5f;

        /// <summary>Metres out, <paramref name="seconds"/> before the dock takes over.</summary>
        public static float DistanceBefore(float seconds)
        {
            float left = Mathf.Max(0f, seconds);
            return left > ApproachSeconds ? FarDistance : StandOff + (DockingSpeed * left) + (Acceleration * left * left / 2f);
        }

        /// <summary>How fast it comes in then.</summary>
        public static float SpeedBefore(float seconds) =>
            seconds > ApproachSeconds ? 0f : DockingSpeed + (Acceleration * Mathf.Max(0f, seconds));

        /// <summary>What its engines do at <paramref name="distance"/> on its way in.</summary>
        public static ShuttleDriveState DriveAt(float distance) => distance >= FarDistance ? ShuttleDriveState.Hyperspace : ShuttleDriveState.Thrust;

        /// <summary>
        /// Metres out, <paramref name="seconds"/> after it turned back or let go at <paramref name="distance"/>, where it came in
        /// at <paramref name="speed"/>.
        /// </summary>
        public static float DistanceAfter(float seconds, float distance, float speed)
        {
            if (distance >= FarDistance || seconds >= JumpsAfter(speed))
                return FarDistance;

            // Off the dock faster and faster, then as evenly to a stop.
            float gaining = Mathf.Min(seconds, (BackingSpeed + speed) / Acceleration);
            float slowing = Mathf.Clamp(seconds - gaining, 0f, BackingSpeed / Acceleration);
            return distance - (speed * gaining) + (Acceleration * gaining * gaining / 2f)
                + (BackingSpeed * slowing) - (Acceleration * slowing * slowing / 2f);
        }

        /// <summary>What its engines do then, <paramref name="untilCentCom"/> seconds before it is there.</summary>
        public static ShuttleDriveState DriveAfter(float seconds, float distance, float speed, float untilCentCom)
        {
            if (distance < FarDistance && seconds < StopsAfter(speed))
                return ShuttleDriveState.Thrust;
            if (distance < FarDistance && seconds < JumpsAfter(speed))
                return ShuttleDriveState.Charging;
            return untilCentCom > CentComSeconds ? ShuttleDriveState.Hyperspace : ShuttleDriveState.Thrust;
        }

        private static float StopsAfter(float speed) => (speed + (2f * BackingSpeed)) / Acceleration;

        private static float JumpsAfter(float speed) => StopsAfter(speed) + ShuttleDrive.ChargeSeconds;
    }
}
