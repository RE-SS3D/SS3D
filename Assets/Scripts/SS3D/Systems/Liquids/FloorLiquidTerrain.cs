using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>What a tile is to liquid on the floor.</summary>
    public enum FloorLiquidTileKind : byte
    {
        /// <summary>No floor: liquid running onto it falls away and is gone.</summary>
        Space = 0,

        /// <summary>A floor it lies on.</summary>
        Floor = 1,

        /// <summary>A wall or window: it never goes there.</summary>
        Wall = 2,
    }

    /// <summary>The tiles liquid runs over (<see cref="FloorLiquidTiles"/>): kept apart from the tilemap for tests.</summary>
    public interface IFloorLiquidTerrain
    {
        FloorLiquidTileKind KindAt(TileCoord tile);

        /// <summary>Whether liquid can pass between a tile and the one on its <paramref name="side"/> (0 +Z, 1 +X, 2 −Z, 3 −X).</summary>
        bool IsOpen(TileCoord tile, int side);

        /// <summary>The wind over a tile, in metres per second: x along +X, y along +Z.</summary>
        Vector2 WindAt(TileCoord tile);
    }

    /// <summary>
    /// The station's tilemap as liquid sees it, by atmos's rules: a wall or window closes a tile, a tile with no plenum is
    /// space, and an edge is shut where either tile blocks it (a closed door blocks all four of its own).
    /// </summary>
    internal sealed class TileFloorLiquidTerrain : IFloorLiquidTerrain
    {
        private readonly TileSubSystem _tiles;

        public TileFloorLiquidTerrain(TileSubSystem tiles)
        {
            _tiles = tiles;
        }

        public FloorLiquidTileKind KindAt(TileCoord tile)
        {
            ITileQueryService query = _tiles != null ? _tiles.QueryService : null;
            if (query == null || !query.TryGetOccupancy(tile, out TileOccupancy occupancy))
            {
                return FloorLiquidTileKind.Space;
            }

            if (occupancy.HasWall && !occupancy.IsDoor)
            {
                return FloorLiquidTileKind.Wall;
            }

            return occupancy.HasPlenum ? FloorLiquidTileKind.Floor : FloorLiquidTileKind.Space;
        }

        public bool IsOpen(TileCoord tile, int side)
        {
            ITileQueryService query = _tiles != null ? _tiles.QueryService : null;
            if (query == null)
            {
                return false;
            }

            // Edge bits run N, E, S, W: the same order as the sides here.
            if (query.TryGetOccupancy(tile, out TileOccupancy own) && (own.BlockedEdges & (1 << side)) != 0)
            {
                return false;
            }

            TileCoord next = FloorLiquidTiles.Beside(tile, side);
            return !query.TryGetOccupancy(next, out TileOccupancy other) || (other.BlockedEdges & (1 << ((side + 2) % 4))) == 0;
        }

        public Vector2 WindAt(TileCoord tile)
        {
            if (!SubSystems.TryGet(out AtmosSubSystem atmos) || atmos.Simulation == null)
            {
                return Vector2.zero;
            }

            Vector3 wind = AtmosWind.Sample(atmos.Simulation, tile);
            return new Vector2(wind.x, wind.z);
        }
    }
}
