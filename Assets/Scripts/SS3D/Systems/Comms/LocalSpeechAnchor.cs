using SS3D.Systems.Entities;
using UnityEngine;

namespace SS3D.Systems.Comms
{
    /// <summary>Where a head's chips hang on the screen: just over the view point.</summary>
    internal static class LocalSpeechAnchor
    {
        private const float WorldHeightOffset = 0.15f;

        /// <summary>False when <paramref name="entity"/>'s head is off the screen or behind the camera.</summary>
        internal static bool TryGetScreenPoint(Camera camera, Entity entity, out Vector3 screenPoint)
        {
            screenPoint = default;
            if (camera == null || entity == null || entity.ViewPoint == null)
            {
                return false;
            }

            screenPoint = camera.WorldToScreenPoint(entity.ViewPoint.transform.position + (Vector3.up * WorldHeightOffset));
            return screenPoint.z > 0f
                && screenPoint.x >= 0f && screenPoint.x <= Screen.width
                && screenPoint.y >= 0f && screenPoint.y <= Screen.height;
        }
    }
}
