using System;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Where liquid that hits something runs down to (cleaning.md §3). A wall's face stands well inside its own tile, which has
    /// no floor for liquid to lie on, so what hits it comes off it, square to the face, to the nearest tile that has one.
    /// </summary>
    public static class LiquidFoot
    {
        // Metres it comes off a wall, the steps it then looks for floor in, and the farthest it goes: past half a tile, as a
        // closed door's face stands near its tile's middle.
        private const float OffTheWall = 0.15f;
        private const float Step = 0.05f;
        private const float Farthest = 0.9f;

        // Flat, a surface's normal is longer than this when it is a wall rather than a floor or a table (30 degrees).
        private const float Steep = 0.5f;

        /// <summary>
        /// The point liquid that hit <paramref name="point"/> lies at. On a wall top or a sill there is no way the face looks, so
        /// it comes back the way it flew (<paramref name="velocity"/>), as it does in a corner, where square to one wall lies the other. Where no floor is near, <paramref name="point"/> itself.
        /// </summary>
        public static Vector3 Of(Vector3 point, Vector3 normal, Vector3 velocity, Func<Vector3, bool> hasFloor)
        {
            Vector3 off = new(normal.x, 0f, normal.z);
            bool wall = off.magnitude > Steep;
            if (!wall && hasFloor(point))
            {
                return point;
            }

            return (wall && TryAlong(point, off, OffTheWall, hasFloor, out Vector3 foot))
                || TryAlong(point, -velocity, Step, hasFloor, out foot)
                    ? foot
                    : point;
        }

        // The first floor on the flat line from `point` along `way`.
        private static bool TryAlong(Vector3 point, Vector3 way, float from, Func<Vector3, bool> hasFloor, out Vector3 foot)
        {
            foot = point;
            way.y = 0f;
            if (way.sqrMagnitude < 1e-4f)
            {
                return false;
            }

            way.Normalize();
            for (float away = from; away <= Farthest; away += Step)
            {
                foot = point + (way * away);
                if (hasFloor(foot))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
