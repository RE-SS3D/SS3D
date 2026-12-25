using System;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Whether anything gets from one tile to the next. <see cref="TileOccupancy.IsBarrier"/> only knows whole tiles; a glass
    /// pane closes one side of an open one, so whoever reaches, walks or puts something down across a side asks here too.
    /// </summary>
    public static class TileCrossing
    {
        /// <summary>A glass pane stands between two tiles that share a side, on either of them; false for tiles that share none.</summary>
        public static bool IsSealed(ITileQueryService query, int mapId, Vector2Int cell, Vector2Int beside)
        {
            Vector2Int step = beside - cell;
            if (query == null || step.sqrMagnitude != 1)
                return false;

            Direction toward = GlassPaneRules.SideToward(step);
            return query.TryGetOccupant(new TileCoord(mapId, cell), TileLayer.GlassPane, toward, out _)
                || query.TryGetOccupant(new TileCoord(mapId, beside), TileLayer.GlassPane, TileHelper.GetOpposite(toward), out _);
        }

        /// <summary>
        /// Whether something held reaches from <paramref name="from"/> into one of the eight tiles around it. A diagonal needs
        /// one of the two ways round the corner open, as /tg/'s <c>Adjacent</c>. Whether <paramref name="to"/> itself is a
        /// barrier is the caller's question.
        /// </summary>
        public static bool IsOpen(Vector2Int from, Vector2Int to, Func<Vector2Int, bool> isBarrier, Func<Vector2Int, Vector2Int, bool> isSealed)
        {
            if (from.x == to.x || from.y == to.y)
                return !isSealed(from, to);

            return IsOpenVia(new Vector2Int(to.x, from.y)) || IsOpenVia(new Vector2Int(from.x, to.y));

            bool IsOpenVia(Vector2Int corner) => !isBarrier(corner) && !isSealed(from, corner) && !isSealed(corner, to);
        }
    }
}
