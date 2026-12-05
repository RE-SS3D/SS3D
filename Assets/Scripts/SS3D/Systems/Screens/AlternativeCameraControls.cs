using System;
using UnityEngine;

namespace SS3D.Systems.Screens
{
    /// <summary>
    /// The "Alternative camera controls" view setting. Off: Ctrl+Q / Ctrl+E snap the camera, a middle-mouse flick snaps
    /// it too, and zoom only moves the camera in and out. On: the same, minus the flick (middle-mouse hold is purely a
    /// smooth rotate); 1 and 3 snap it a quarter turn (<c>InputSubSystem.AlternativeSnapLeft/Right</c>, rebindable);
    /// and zooming in lowers the view angle by up to <see cref="ZoomTiltFraction"/> (<see cref="ZoomTiltDegrees"/>).
    /// Purely what this player sees: the player setting pushes <see cref="SetEnabled"/> and nothing is synced.
    /// <para>
    /// Pushed, not read: Screens must not depend on Settings (<c>SystemsFolderCycleTests</c>).
    /// </para>
    /// </summary>
    public static class AlternativeCameraControls
    {
        /// <summary>How much lower the view angle gets at full zoom-in, as a share of the angle (60° looks 51° low).</summary>
        public const float ZoomTiltFraction = 0.15f;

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
            if (farDistance <= nearDistance)
            {
                return 0f;
            }

            float zoomedIn = Mathf.Clamp01((farDistance - distance) / (farDistance - nearDistance));
            float drop = ZoomTiltFraction * angle * zoomedIn;
            return -Mathf.Min(drop, Mathf.Max(0f, angle - minAngle));
        }
    }
}
