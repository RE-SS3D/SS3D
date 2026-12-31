using SS3D.Core;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// Nobody is shot over a wall (combat.md §3). Someone on a table stands with their head above a 2 m wall or window, and a
    /// shot at it from the floor or from another table rises over one that stands close to them.
    /// </summary>
    internal static class ShotOverWalls
    {
        private static readonly RaycastHit[] Hits = new RaycastHit[32];

        /// <summary>
        /// When a shot from <paramref name="origin"/> to <paramref name="target"/> clears something as high as a wall,
        /// <paramref name="lowered"/> is where to send it instead: straight below the target, under the wall tops, so it hits what it
        /// would have cleared. What is lower than a wall (a locker) may be shot over.
        /// </summary>
        public static bool TryLower(Vector3 origin, Vector3 target, int cover, out Vector3 lowered)
        {
            lowered = StationBounds.BelowWallTops(target);
            if (target.y <= StationBounds.LowWallTop)
            {
                return false;
            }

            Vector3 way = lowered - origin;
            int count = Physics.RaycastNonAlloc(origin, way.normalized, Hits, way.magnitude, cover, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (Hits[i].collider.bounds.max.y >= StationBounds.LowWallTop)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
