using System.Collections.Generic;
using SS3D.Systems.Liquids;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>A hand-made station for floor liquid tests: floor, walls and shut edges, with the same wind over every tile.</summary>
    internal sealed class FakeFloorTerrain : IFloorLiquidTerrain
    {
        public readonly Dictionary<Vector2Int, FloorLiquidTileKind> Kinds = new();

        // A tile and side whose edge is shut.
        public readonly HashSet<(Vector2Int Tile, int Side)> Blocked = new();

        // The same wind over every tile.
        public Vector2 Wind;

        public Vector2 WindAt(TileCoord tile) => Wind;

        public void Floor(int minX, int minY, int maxX, int maxY)
        {
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    Kinds[new Vector2Int(x, y)] = FloorLiquidTileKind.Floor;
                }
            }
        }

        public void WallRing(int minX, int minY, int maxX, int maxY)
        {
            for (int x = minX; x <= maxX; x++)
            {
                Kinds[new Vector2Int(x, minY)] = FloorLiquidTileKind.Wall;
                Kinds[new Vector2Int(x, maxY)] = FloorLiquidTileKind.Wall;
            }

            for (int y = minY; y <= maxY; y++)
            {
                Kinds[new Vector2Int(minX, y)] = FloorLiquidTileKind.Wall;
                Kinds[new Vector2Int(maxX, y)] = FloorLiquidTileKind.Wall;
            }
        }

        public void Block(int x, int y, int side)
        {
            Blocked.Add((new Vector2Int(x, y), side));
        }

        public FloorLiquidTileKind KindAt(TileCoord tile)
        {
            return Kinds.TryGetValue(tile.Grid, out FloorLiquidTileKind kind) ? kind : FloorLiquidTileKind.Space;
        }

        public bool IsOpen(TileCoord tile, int side)
        {
            TileCoord next = FloorLiquidTiles.Beside(tile, side);
            return !Blocked.Contains((tile.Grid, side)) && !Blocked.Contains((next.Grid, (side + 2) % 4));
        }
    }
}
