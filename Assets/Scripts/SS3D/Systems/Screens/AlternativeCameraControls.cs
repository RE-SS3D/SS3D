using System;
using UnityEngine;

namespace SS3D.Systems.Screens
{
    /// <summary>
    /// The "Alternative camera controls" view setting. Off: Ctrl+Q / Ctrl+E snap the camera, a middle-mouse flick snaps
    /// it too, and zoom only moves the camera in and out. On: the same, minus the flick (middle-mouse hold is purely a
    /// smooth rotate); 1 and 3 snap it a quarter turn (<c>InputSubSystem.AlternativeSnapLeft/Right</c>, rebindable);
    /// and zooming in lowers the view angle by up to <see cref="ZoomTiltFraction"/> (<see cref="ZoomTiltDegrees"/>) and
    /// looks up to <see cref="ZoomLookAheadMeters"/> past the character's head (<see cref="ZoomLookAhead"/>), from a
    /// camera that sits up to <see cref="ZoomBackMeters"/> farther back (<see cref="ZoomBack"/>).
    /// Purely what this player sees: the player setting pushes <see cref="SetEnabled"/> and nothing is synced.
    /// <para>
    /// Pushed, not read: Screens must not depend on Settings (<c>SystemsFolderCycleTests</c>).
    /// </para>
    /// </summary>
    public static class AlternativeCameraControls
    {
        /// <summary>How much lower the view angle gets at full zoom-in, as a share of the angle (60° looks 51° low).</summary>
        public const float ZoomTiltFraction = 0.15f;

        /// <summary>
        /// How far past the character's head the camera looks at full zoom-in, in metres. The camera sits about 1.6 m from
        /// the head there, so 0.6 m moves the head from the middle of the screen into its lower half.
        /// </summary>
        public const float ZoomLookAheadMeters = 0.6f;

        /// <summary>
        /// How far the camera slides back at full zoom-in, in metres: away from the head along the camera's direction over
        /// the floor, with the look point where it was. Without it the closest view sits almost over the head.
        /// </summary>
        public const float ZoomBackMeters = 0.2f;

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
        /// How many degrees to add to the camera's view angle (above the body) for the zoom: 0 fully zoomed out, falling
        /// to <c>-ZoomTiltFraction * angle</c> fully zoomed in, linear in between. Never takes the view below
        /// <paramref name="minAngle"/>: lower views read as a wall of black under the fog of war.
        /// </summary>
        /// <param name="angle">The view angle the player set, degrees above the body.</param>
        /// <param name="distance">The zoom distance, on the zoom wheel's scale.</param>
        /// <param name="nearDistance">The closest zoom distance (full zoom-in).</param>
        /// <param name="farDistance">The farthest zoom distance (zoomed out).</param>
        /// <param name="minAngle">The lowest view angle the camera ever shows.</param>
        public static float ZoomTiltDegrees(float angle, float distance, float nearDistance, float farDistance, float minAngle)
        {
            float zoomedIn = ZoomedIn(distance, nearDistance, farDistance);
            float drop = ZoomTiltFraction * angle * zoomedIn;
            return -Mathf.Min(drop, Mathf.Max(0f, angle - minAngle));
        }

        /// <summary>
        /// How far past the character's head, along the view direction over the floor, the camera looks: 0 fully zoomed
        /// out, rising linearly to <see cref="ZoomLookAheadMeters"/> fully zoomed in, so a close view shows what is in
        /// front of the character instead of centring on their head. Together with <see cref="ZoomBack"/> it never points
        /// the view under <paramref name="minAngle"/>, the same floor the zoom tilt keeps (a view that low reads as a wall
        /// of black): when the floor binds, both shrink by the same share.
        /// </summary>
        /// <param name="angle">The camera's view angle above the body, zoom tilt included, degrees.</param>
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
        /// How far back, away from the head over the floor, the camera slides for the zoom: 0 fully zoomed out, rising
        /// linearly to <see cref="ZoomBackMeters"/> fully zoomed in. Shares the lowest-angle floor with
        /// <see cref="ZoomLookAhead"/>; the parameters are the same.
        /// </summary>
        public static float ZoomBack(float angle, float orbitRadius, float distance, float nearDistance, float farDistance, float minAngle)
        {
            return ZoomBackMeters * ZoomReach(angle, orbitRadius, distance, nearDistance, farDistance, minAngle);
        }

        /// <summary>
        /// The share (0 to 1) of the full look-ahead and back shift the zoom allows: how zoomed in it is, cut so the
        /// look direction stays at or above <paramref name="minAngle"/>. A camera <c>orbitRadius</c> away at <c>angle</c>
        /// that moves back by <c>back</c> and looks <c>ahead</c> past the head points down at least minAngle while
        /// <c>back + ahead &lt;= orbitRadius * sin(angle - minAngle) / sin(minAngle)</c>.
        /// </summary>
        private static float ZoomReach(float angle, float orbitRadius, float distance, float nearDistance, float farDistance, float minAngle)
        {
            float zoomedIn = ZoomedIn(distance, nearDistance, farDistance);
            if (zoomedIn <= 0f || angle <= minAngle || minAngle <= 0f)
            {
                return 0f;
            }

            float room = orbitRadius * Mathf.Sin((angle - minAngle) * Mathf.Deg2Rad) / Mathf.Sin(minAngle * Mathf.Deg2Rad);
            float wanted = (ZoomLookAheadMeters + ZoomBackMeters) * zoomedIn;
            return zoomedIn * Mathf.Clamp01(room / wanted);
        }

        /// <summary>0 at or past the farthest zoom, 1 at or past the closest; 0 for a zoom range with no width.</summary>
        private static float ZoomedIn(float distance, float nearDistance, float farDistance)
        {
            return farDistance <= nearDistance ? 0f : Mathf.Clamp01((farDistance - distance) / (farDistance - nearDistance));
        }
    }
}
