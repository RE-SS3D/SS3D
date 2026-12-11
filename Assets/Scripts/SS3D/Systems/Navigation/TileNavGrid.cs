using SS3D.Systems.Tile;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Navigation
{
    /// <summary>
    /// The live tile map as a <see cref="INavGrid"/>, read straight from <see cref="ITileQueryService.TryGetOccupancy"/>, so
    /// an airlock that just closed blocks the next search. Space beyond the map counts only within
    /// <see cref="SpaceMargin"/> tiles of it, which bounds a flyer's search. Main thread only.
    /// </summary>
    public sealed class TileNavGrid : INavGrid
    {
        /// <summary>How far past the map's chunks a flyer may path through open space.</summary>
        public const int SpaceMargin = 12;

        private readonly TileMap _map;
        private readonly ITileQueryService _query;
        private readonly NavMode _mode;

        /// <summary>Tiles already read during the current search: one occupancy read per tile per search.</summary>
        private readonly Dictionary<Vector2Int, bool> _seen = new();

        private RectInt _bounds;
        private int _boundsVersion = -1;

        public TileNavGrid(TileMap map, ITileQueryService query, NavMode mode)
        {
            _map = map;
            _query = query;
            _mode = mode;
        }

        public NavMode Mode => _mode;

        public void BeginSearch()
        {
            _seen.Clear();
            if (_boundsVersion != _map.StructureVersion)
            {
                _bounds = ComputeBounds(_map);
                _boundsVersion = _map.StructureVersion;
            }
        }

        public bool IsPassable(Vector2Int cell)
        {
            if (_seen.TryGetValue(cell, out bool known))
            {
                return known;
            }

            bool passable = _bounds.Contains(cell) && IsPassableNow(cell);
            _seen[cell] = passable;
            return passable;
        }

        /// <summary>One tile, read now and not remembered: the mover's check of the next steps on its path.</summary>
        public bool IsPassableNow(Vector2Int cell)
        {
            bool hasCell = _query.TryGetOccupancy(new TileCoord(_map.MapId, cell), out TileOccupancy occupancy);
            return NavWalkability.IsPassable(hasCell, occupancy, _mode);
        }

        private static RectInt ComputeBounds(TileMap map)
        {
            int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
            foreach (TileChunkRef chunk in map.GetChunkRefs())
            {
                int x = Mathf.RoundToInt(chunk.Origin.x);
                int y = Mathf.RoundToInt(chunk.Origin.z);
                minX = Mathf.Min(minX, x);
                minY = Mathf.Min(minY, y);
                maxX = Mathf.Max(maxX, x + TileConstants.ChunkSize);
                maxY = Mathf.Max(maxY, y + TileConstants.ChunkSize);
            }

            if (minX == int.MaxValue)
            {
                return new RectInt(0, 0, 0, 0);
            }

            return new RectInt(minX - SpaceMargin, minY - SpaceMargin,
                maxX - minX + SpaceMargin * 2, maxY - minY + SpaceMargin * 2);
        }
    }
}
