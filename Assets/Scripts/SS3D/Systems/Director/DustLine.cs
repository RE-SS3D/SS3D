using System;
using UnityEngine;

namespace SS3D.Systems.Director
{
    /// <summary>What a tile is to something flying in from space.</summary>
    public enum HullTile
    {
        Space,

        /// <summary>A wall or window.</summary>
        Hull,

        /// <summary>Open deck in a room.</summary>
        Room,

        /// <summary>Anything else built: a door, a catwalk, deck in no room.</summary>
        Other,
    }

    /// <summary>A straight line in from space to the first thing in its way (event-director.md §5, Space dust).</summary>
    public static class DustLine
    {
        /// <summary>
        /// Follows <paramref name="step"/> from <paramref name="from"/>, in space, for up to <paramref name="length"/> tiles. True when
        /// the first thing it meets is hull with a room right behind it.
        /// </summary>
        public static bool TryTrace(Vector2Int from, Vector2Int step, int length, Func<Vector2Int, HullTile> at, out Vector2Int hull)
        {
            hull = from;
            for (int i = 0; i < length; i++, hull += step)
            {
                HullTile tile = at(hull);
                if (tile != HullTile.Space)
                {
                    return tile == HullTile.Hull && at(hull + step) == HullTile.Room;
                }
            }

            return false;
        }
    }
}
