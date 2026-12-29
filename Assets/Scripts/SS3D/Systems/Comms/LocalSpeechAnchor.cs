using SS3D.Systems.Entities;
using SS3D.Systems.Inputs;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Comms
{
    /// <summary>Where a head's chips hang: just over the view point.</summary>
    internal static class LocalSpeechAnchor
    {
        private const float WorldHeightOffset = 0.15f;

        /// <summary>
        /// The head's point on <paramref name="host"/>: x from its left edge and y up from its bottom edge, in the panel
        /// units the chips' <c>left</c> and <c>bottom</c> take. False when <paramref name="entity"/>'s head is off the
        /// screen or behind the camera, or the host has no layout yet.
        /// </summary>
        /// <remarks>
        /// Camera pixels are not panel units. The shell's panel is constant physical size (screen dpi / 96) times the
        /// player's UI scale, so on a high-dpi screen, or with the UI scale off 100 %, raw pixels put the chips far from
        /// the head, often off the screen.
        /// </remarks>
        internal static bool TryGetHostPoint(ScreenProjector projector, Camera camera, Entity entity, VisualElement host, out Vector2 point)
        {
            point = default;
            if (camera == null || entity == null || entity.ViewPoint == null || host?.panel == null)
            {
                return false;
            }

            Vector3 above = entity.ViewPoint.transform.position + (Vector3.up * WorldHeightOffset);
            if (!projector.TryProject(camera, above, out Vector2 screen) || screen.x < 0f || screen.x > Screen.width || screen.y < 0f || screen.y > Screen.height)
            {
                return false;
            }

            Vector2 local = host.WorldToLocal(InputInterface.ScreenToPanel(host.panel, screen));
            point = new Vector2(local.x, host.layout.height - local.y);
            return !float.IsNaN(point.x) && !float.IsNaN(point.y);
        }
    }
}
