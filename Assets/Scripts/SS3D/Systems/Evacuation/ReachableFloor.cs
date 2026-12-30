using System;
using System.Collections.Generic;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Evacuation
{
    /// <summary>
    /// The floor somebody can walk to from a tile, nearest first: what an arriving or leaving shuttle moves goes there, and never
    /// to the other side of a wall.
    /// </summary>
    public static class ReachableFloor
    {
        /// <summary>Open floor a person can stand on: no wall, door or solid furniture.</summary>
        public static bool IsWalkable(in TileOccupancy there) => there.HasPlenum && !there.HasWall && !there.IsDoor && !there.BlocksWalker;

        /// <summary>
        /// The walkable tiles within <paramref name="radius"/> of <paramref name="start"/>. The way there leads through a door,
        /// open or shut, only when <paramref name="opensDoor"/> says so. <paramref name="start"/> itself may be taken.
        /// </summary>
        public static IEnumerable<TileCoord> From(ITileQueryService query, TileCoord start, int radius, Predicate<TileCoord> opensDoor = null)
        {
            HashSet<TileCoord> seen = new() { start };
            Queue<TileCoord> open = new();
            open.Enqueue(start);
            while (open.Count > 0)
            {
                TileCoord here = open.Dequeue();
                bool isMapped = query.TryGetOccupancy(here, out TileOccupancy there);
                bool isWalkable = isMapped && IsWalkable(there);
                if (isWalkable)
                    yield return here;
                else if (here != start && !(isMapped && there.IsDoor && opensDoor != null && opensDoor(here)))
                    continue;

                foreach (Direction side in TileHelper.CardinalDirections())
                {
                    Vector2Int step = TileHelper.CoordinateDifferenceInFrontFacingDirection(side);
                    TileCoord next = here.Offset(step);
                    Vector2Int off = next.Grid - start.Grid;
                    if (Mathf.Max(Mathf.Abs(off.x), Mathf.Abs(off.y)) <= radius
                        && !TileCrossing.IsSealed(query, here.MapId, here.Grid, next.Grid) && seen.Add(next))
                    {
                        open.Enqueue(next);
                    }
                }
            }
        }
    }
}
