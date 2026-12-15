using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>What a tile's four sides and corners are to liquid on it (<see cref="FloorLiquidTiles"/>), by the terrain's rules.</summary>
    internal static class FloorLiquidEdges
    {
        /// <summary>
        /// The sides open to a floor and to space, and the sides shut by a whole tile: a wall or window, or a floor tile shut on
        /// every side, which is a shut door. A pool is drawn on into those, out of sight (FloorLiquidBlob.Solid); a side shut
        /// by an edge, with floor beyond it, isn't one. And the corners it runs through (<see cref="Pinches"/>).
        /// </summary>
        public static (byte Floors, byte Spills, byte Solids, byte Pinches) Of(IFloorLiquidTerrain terrain, TileCoord coord)
        {
            byte floors = 0;
            byte spills = 0;
            byte solids = 0;
            byte walls = 0;
            for (int side = 0; side < 4; side++)
            {
                TileCoord beside = FloorLiquidTiles.Beside(coord, side);
                FloorLiquidTileKind next = terrain.KindAt(beside);
                bool open = terrain.IsOpen(coord, side);
                if (open && next == FloorLiquidTileKind.Floor)
                {
                    floors |= (byte)(1 << side);
                }
                else if (open && next == FloorLiquidTileKind.Space)
                {
                    spills |= (byte)(1 << side);
                }
                else if (next == FloorLiquidTileKind.Wall || (next == FloorLiquidTileKind.Floor && IsShutAllRound(terrain, beside)))
                {
                    solids |= (byte)(1 << side);
                }

                if (next == FloorLiquidTileKind.Wall)
                {
                    walls |= (byte)(1 << side);
                }
            }

            return (floors, spills, solids, Pinches(terrain, coord, walls));
        }

        /// <summary>A shut door's liquid can go out at a side: there is floor beyond, and not another shut door.</summary>
        public static bool CanTakeOut(IFloorLiquidTerrain terrain, TileCoord door, int side)
        {
            TileCoord beside = FloorLiquidTiles.Beside(door, side);
            return terrain.KindAt(beside) == FloorLiquidTileKind.Floor && !IsShutAllRound(terrain, beside);
        }

        /// <summary>The side of a shut door nearest a point on it (metres from its middle) with floor beyond, or -1 if none has.</summary>
        public static int OutOfDoor(IFloorLiquidTerrain terrain, TileCoord door, Vector2 at)
        {
            int best = -1;
            for (int side = 0; side < 4; side++)
            {
                if (CanTakeOut(terrain, door, side) && (best < 0 || Vector2.Dot(at, Toward(side)) > Vector2.Dot(at, Toward(best))))
                {
                    best = side;
                }
            }

            return best;
        }

        /// <summary>The tile past a corner of <paramref name="coord"/>: corner 0 lies between sides 0 and 1 (+Z and +X), and so on round.</summary>
        public static TileCoord Diagonal(TileCoord coord, int corner) =>
            FloorLiquidTiles.Beside(FloorLiquidTiles.Beside(coord, corner), (corner + 1) % 4);

        /// <summary>A corner's way out of the tile (<see cref="Diagonal"/>), one metre along each of its two sides.</summary>
        public static Vector2 Corner(int corner) => Toward(corner) + Toward((corner + 1) % 4);

        /// <summary>No side of the tile lets liquid through: a shut door.</summary>
        public static bool IsShutAllRound(IFloorLiquidTerrain terrain, TileCoord tile)
        {
            for (int side = 0; side < 4; side++)
            {
                if (terrain.IsOpen(tile, side))
                {
                    return false;
                }
            }

            return true;
        }

        // A bit per corner where two walls meet only corner to corner: the dual-grid walls leave a gap between them there, and
        // liquid runs through it (owner, 2026-12-12) to the floor diagonally beyond, if that isn't a shut door. Worked out with
        // the other edges, when the terrain's lookups are remembered: a wall's lookup is slow.
        private static byte Pinches(IFloorLiquidTerrain terrain, TileCoord coord, byte walls)
        {
            byte pinches = 0;
            for (int corner = 0; corner < 4; corner++)
            {
                int other = (corner + 1) % 4;
                if ((walls & (1 << corner)) != 0 && (walls & (1 << other)) != 0
                    && CanTakeOut(terrain, FloorLiquidTiles.Beside(coord, other), corner))
                {
                    pinches |= (byte)(1 << corner);
                }
            }

            return pinches;
        }

        // A side's way out of the tile (0 +Z, 1 +X, 2 −Z, 3 −X).
        private static Vector2 Toward(int side) => side switch { 0 => Vector2.up, 1 => Vector2.right, 2 => Vector2.down, _ => Vector2.left };

        /// <summary>How readily liquid crosses the edge between two tiles: fixed per edge, 0.5 to 1.5.</summary>
        public static float Pace(TileCoord a, TileCoord b)
        {
            if (a.Grid.x > b.Grid.x || (a.Grid.x == b.Grid.x && a.Grid.y > b.Grid.y))
            {
                (a, b) = (b, a);
            }

            uint hash = (uint)a.Grid.x * 73856093u ^ (uint)a.Grid.y * 19349663u ^ (uint)b.Grid.x * 83492791u
                        ^ (uint)b.Grid.y * 2654435761u;
            hash ^= hash >> 15;
            hash *= 2246822519u;
            hash ^= hash >> 13;
            return 0.5f + (hash % 1001u) / 1000f;
        }
    }
}
