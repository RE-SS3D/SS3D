using UnityEngine;

namespace SS3D.Systems.Evacuation
{
    /// <summary>
    /// How far the shuttle is from its place at the dock, straight out from it, by the clock (<c>round-end.md</c> §3). It
    /// comes in nose first, slowing down, to a standoff the dock draws it in from; it leaves the way it came. Pure C#.
    /// </summary>
    public static class EvacShuttleRoute
    {
        /// <summary>Where the dock takes over (metres out).</summary>
        public const float StandOff = 1.5f;

        /// <summary>Its speed there, and in flight (metres a second).</summary>
        public const float DockingSpeed = 1f;
        public const float CruiseSpeed = 8f;

        private const float Acceleration = 0.5f;

        /// <summary>How long it slows down for, and how long before docking it sets off: until then it waits out of sight.</summary>
        private const float BrakingSeconds = (CruiseSpeed - DockingSpeed) / Acceleration;
        private const float SetOffSeconds = 40f;

        private const float BrakingMetres = StandOff + (DockingSpeed * BrakingSeconds) + (Acceleration * BrakingSeconds * BrakingSeconds / 2f);

        /// <summary>Where it waits (metres out).</summary>
        public const float FarDistance = BrakingMetres + (CruiseSpeed * (SetOffSeconds - BrakingSeconds));

        /// <summary>Metres out, <paramref name="seconds"/> before the dock takes over.</summary>
        public static float DistanceBefore(float seconds)
        {
            float left = Mathf.Clamp(seconds, 0f, SetOffSeconds);
            return left > BrakingSeconds
                ? BrakingMetres + (CruiseSpeed * (left - BrakingSeconds))
                : StandOff + (DockingSpeed * left) + (Acceleration * left * left / 2f);
        }

        /// <summary>How fast it comes in then.</summary>
        public static float SpeedBefore(float seconds) =>
            seconds >= SetOffSeconds ? 0f : Mathf.Min(CruiseSpeed, DockingSpeed + (Acceleration * Mathf.Max(0f, seconds)));

        /// <summary>
        /// Metres out, <paramref name="seconds"/> after it turned back or let go at <paramref name="distance"/>, where it came in
        /// at <paramref name="speed"/>.
        /// </summary>
        public static float DistanceAfter(float seconds, float distance, float speed)
        {
            float gaining = Mathf.Min(seconds, (CruiseSpeed + speed) / Acceleration);
            float reached = distance - (speed * gaining) + (Acceleration * gaining * gaining / 2f);
            return Mathf.Clamp(reached + (CruiseSpeed * (seconds - gaining)), 0f, FarDistance);
        }
    }
}
