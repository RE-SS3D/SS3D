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
        /// it comes back the way it flew (<paramref name="velocity"/>). Where no floor is near, <paramref name="point"/> itself.
        /// </summary>
        public static Vector3 Of(Vector3 point, Vector3 normal, Vector3 velocity, Func<Vector3, bool> hasFloor)
        {
            Vector3 off = new(normal.x, 0f, normal.z);
            bool wall = off.magnitude > Steep;
            if (!wall)
            {
                if (hasFloor(point))
                {
                    return point;
                }

                off = new Vector3(-velocity.x, 0f, -velocity.z);
                if (off.sqrMagnitude < 1e-4f)
                {
                    return point;
                }
            }

            off.Normalize();
            for (float away = wall ? OffTheWall : Step; away <= Farthest; away += Step)
            {
                Vector3 at = point + (off * away);
                if (hasFloor(at))
                {
                    return at;
                }
            }

            return point;
        }
    }
}
