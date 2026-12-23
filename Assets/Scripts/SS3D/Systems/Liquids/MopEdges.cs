using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// The walls and doorways that come clean with the floor tile beside them (cleaning.md §3): neither has floor to aim a mop
    /// at, so what lies on a wall's foot or a doorway's sill could otherwise never be mopped.
    /// </summary>
    internal static class MopEdges
    {
        /// <summary>
        /// The wall and door tiles touching <paramref name="tile"/>. One at a corner counts only when a tile beside both is no
        /// wall: past an inside corner lies another room.
        /// </summary>
        public static List<TileCoord> Around(TileCoord tile, Func<TileCoord, TileObjectGenericType> turfAt)
        {
            List<TileCoord> edges = new();
            for (int y = -1; y <= 1; y++)
            {
                for (int x = -1; x <= 1; x++)
                {
                    TileCoord beside = tile.Offset(x, y);
                    if ((x == 0 && y == 0) || turfAt(beside) is not (TileObjectGenericType.Wall or TileObjectGenericType.Door))
                    {
                        continue;
                    }

                    bool pastInsideCorner = x != 0 && y != 0 && turfAt(tile.Offset(x, 0)) == TileObjectGenericType.Wall
                        && turfAt(tile.Offset(0, y)) == TileObjectGenericType.Wall;
                    if (!pastInsideCorner)
                    {
                        edges.Add(beside);
                    }
                }
            }

            return edges;
        }

        /// <summary>Server: the ones on the station's map.</summary>
        public static List<TileCoord> Around(TileCoord tile) =>
            SubSystems.TryGet(out TileSubSystem tiles) && tiles.QueryService != null ? Around(tile, at => TurfAt(tiles, at)) : new List<TileCoord>();

        private static TileObjectGenericType TurfAt(TileSubSystem tiles, TileCoord tile) =>
            tiles.QueryService.TryGetOccupant(tile, TileLayer.Turf, Direction.North, out ITileOccupant turf) && turf is PlacedTileObject placed && placed != null
                ? placed.GenericType
                : TileObjectGenericType.None;
    }
}
