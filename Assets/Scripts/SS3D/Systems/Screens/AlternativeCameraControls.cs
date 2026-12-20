#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using UnityEngine;

namespace SS3D.Systems.Screens
{
    /// <summary>
    /// The "Alternative camera controls" view setting. Off: Ctrl+Q / Ctrl+E snap the camera, a middle-mouse flick snaps
    /// it too. On: the same, minus the flick (middle-mouse hold is purely a smooth rotate); 1 and 3 snap it a quarter
    /// turn (<c>InputSubSystem.AlternativeSnapLeft/Right</c>, rebindable); and zooming in looks up to
    /// <see cref="ZoomLookAheadMeters"/> past the character's head (<see cref="ZoomLookAhead"/>).
    /// Purely what this player sees: the player setting pushes <see cref="SetEnabled"/> and nothing is synced.
    /// <para>
    /// Pushed, not read: Screens must not depend on Settings (<c>SystemsFolderCycleTests</c>).
    /// </para>
    /// </summary>
    public static class AlternativeCameraControls
    {
        /// <summary>
        /// How far past the character's head the camera looks at full zoom-in, in metres. The camera sits about 1.6 m from
        /// the head there, so 0.6 m moves the head from the middle of the screen into its lower half.
        /// </summary>
        public const float ZoomLookAheadMeters = 0.6f;

        /// <summary>Whether the alternative controls are on for this player.</summary>
        public static bool Enabled { get; private set; }

        /// <summary>After <see cref="Enabled"/> changes, with the new value.</summary>
        public static event Action<bool> Changed;

        public static void SetEnabled(bool on)
        {
            if (Enabled == on)
            {
                return;
            }

            Enabled = on;
            Changed?.Invoke(on);
        }

        /// <summary>
        /// How far past the character's head, along the view direction over the floor, the camera looks: 0 fully zoomed
        /// out, rising linearly to <see cref="ZoomLookAheadMeters"/> fully zoomed in, so a close view shows what is in
        /// front of the character instead of centring on their head. It never points the view under
        /// <paramref name="minAngle"/> (a view that low reads as a wall of black): when that floor binds, it shrinks.
        /// </summary>
        /// <param name="angle">The camera's view angle above the body, the zoom's drop included, degrees.</param>
        /// <param name="orbitRadius">How far the camera sits from the head, in metres.</param>
        /// <param name="distance">The zoom distance, on the zoom wheel's scale.</param>
        /// <param name="nearDistance">The closest zoom distance (full zoom-in).</param>
        /// <param name="farDistance">The farthest zoom distance (zoomed out).</param>
        /// <param name="minAngle">The lowest the look direction ever points, degrees below the horizon.</param>
        public static float ZoomLookAhead(float angle, float orbitRadius, float distance, float nearDistance, float farDistance, float minAngle)
        {
            return ZoomLookAheadMeters * ZoomReach(angle, orbitRadius, distance, nearDistance, farDistance, minAngle);
        }

        /// <summary>
        /// The share (0 to 1) of the full look-ahead the zoom allows: how zoomed in it is, cut so the look direction stays
        /// at or above <paramref name="minAngle"/>. A camera <c>orbitRadius</c> away at <c>angle</c> that looks
        /// <c>ahead</c> past the head points down at least minAngle while
        /// <c>ahead &lt;= orbitRadius * sin(angle - minAngle) / sin(minAngle)</c>.
        /// </summary>
        private static float ZoomReach(float angle, float orbitRadius, float distance, float nearDistance, float farDistance, float minAngle)
        {
            float zoomedIn = ZoomedIn(distance, nearDistance, farDistance);
            if (zoomedIn <= 0f || angle <= minAngle || minAngle <= 0f)
            {
                return 0f;
            }

            float room = orbitRadius * Mathf.Sin((angle - minAngle) * Mathf.Deg2Rad) / Mathf.Sin(minAngle * Mathf.Deg2Rad);
            float wanted = ZoomLookAheadMeters * zoomedIn;
            return zoomedIn * Mathf.Clamp01(room / wanted);
        }

        /// <summary>0 at or past the farthest zoom, 1 at or past the closest; 0 for a zoom range with no width.</summary>
        private static float ZoomedIn(float distance, float nearDistance, float farDistance)
        {
            return farDistance <= nearDistance ? 0f : Mathf.Clamp01((farDistance - distance) / (farDistance - nearDistance));
        }
    }
}
