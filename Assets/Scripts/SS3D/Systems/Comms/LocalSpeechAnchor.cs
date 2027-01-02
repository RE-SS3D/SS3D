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

        // Panel units a chip's foot keeps from the edges: half its greatest width (LocalSpeechBubble.uss) beside the health column, the hand slots, its height.
        private const float EdgeX = 330f;
        private const float EdgeBottom = 150f;
        private const float EdgeTop = 90f;

        /// <summary>
        /// The head's point on <paramref name="host"/>: x from its left edge and y up from its bottom edge, in the panel
        /// units the chips' <c>left</c> and <c>bottom</c> take. False when <paramref name="entity"/>'s head is off the
        /// screen or behind the camera, or the host has no layout yet.
        /// </summary>
        /// <remarks>
        /// Camera pixels are not panel units. The shell's panel is scaled by the screen's height and the
        /// player's UI scale, so on a 4K screen, or with the UI scale off 100 %, raw pixels put the chips far from
        /// the head, often off the screen.
        /// </remarks>
        internal static bool TryGetHostPoint(ScreenProjector projector, Camera camera, Entity entity, VisualElement host, out Vector2 point)
        {
            point = default;
            return entity != null && entity.ViewPoint != null
                && TryGetHostPoint(projector, camera, entity.ViewPoint.transform.position + (Vector3.up * WorldHeightOffset), host, out point);
        }

        /// <summary>
        /// For a line from a place that may be out of the picture, such as a camera on the wall behind the viewer: its
        /// point, or the spot at the screen's edge nearest to it, so the words are always readable.
        /// </summary>
        internal static bool TryGetNearestHostPoint(ScreenProjector projector, Camera camera, Vector3 above, VisualElement host, out Vector2 point)
        {
            point = default;
            if (camera == null || host?.panel == null) return false;
            // Behind the camera the picture is mirrored; that is below the screen's bottom edge.
            if (!projector.TryProject(camera, above, out Vector2 screen)) screen = new Vector2(Screen.width - screen.x, 0f);
            Vector2 local = host.WorldToLocal(InputInterface.ScreenToPanel(host.panel, screen));
            point = Inside(new Vector2(local.x, host.layout.height - local.y), host.layout.size);
            return !float.IsNaN(point.x) && !float.IsNaN(point.y);
        }

        /// <summary><paramref name="point"/> moved as little as needed for a whole chip to fit on <paramref name="size"/>, clear of the hands below.</summary>
        internal static Vector2 Inside(Vector2 point, Vector2 size) => new(
            Mathf.Clamp(point.x, EdgeX, Mathf.Max(EdgeX, size.x - EdgeX)),
            Mathf.Clamp(point.y, EdgeBottom, Mathf.Max(EdgeBottom, size.y - EdgeTop)));

        /// <summary>The same for a place in the world.</summary>
        internal static bool TryGetHostPoint(ScreenProjector projector, Camera camera, Vector3 above, VisualElement host, out Vector2 point)
        {
            point = default;
            if (camera == null || host?.panel == null)
            {
                return false;
            }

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
