using SS3D.Systems.Shuttles;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Evacuation
{
    /// <summary>What the shuttle is made of, and the place at the station it flies to.</summary>
    internal sealed class EvacShuttleParts
    {
        public EvacShuttleParts(TileSubSystem tiles, ShuttleGrid grid, TileMap map, TileEdge hatch, TileEdge dock)
        {
            Tiles = tiles;
            Grid = grid;
            Map = map;
            Hatch = hatch;
            Dock = dock;
            Place = DockFit.Pose(hatch, dock);
        }

        public TileSubSystem Tiles { get; }

        public ShuttleGrid Grid { get; }

        public TileMap Map { get; }

        /// <summary>Its door, on its own map.</summary>
        public TileEdge Hatch { get; }

        /// <summary>The station's airlock it docks at.</summary>
        public TileEdge Dock { get; }

        /// <summary>Where it stands when docked.</summary>
        public GridFrame Place { get; }

        /// <summary>Open floor a person can stand on: no wall, door or solid furniture.</summary>
        public bool IsWalkable(TileCoord cell) => Tiles.QueryService.TryGetOccupancy(cell, out TileOccupancy there)
            && there.HasPlenum && !there.HasWall && !there.IsDoor && !there.BlocksWalker;

        /// <summary>Whether <paramref name="world"/> is on a tile it covers when docked.</summary>
        public bool IsInPlace(Vector3 world) => TileMapRegistry.HasFloor(Map, Place.PointToLocal(world));
    }
}
