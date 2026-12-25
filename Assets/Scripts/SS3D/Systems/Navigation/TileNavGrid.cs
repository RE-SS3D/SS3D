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
        /// <summary>
        /// What breaking through one tile is worth in steps: a creature goes up to this much further round rather than bite
        /// through a door or window.
        /// </summary>
        public const float BreakTileCost = 20f;

        private const byte Blocked = 0;
        private const byte Open = 1;
        private const byte Breakable = 2;

        private readonly NavMode _mode;
        private readonly bool _breaksThrough;
        private readonly System.Func<Vector2Int, bool> _extraBlocked;
        private readonly System.Func<Vector2Int, bool> _opensDoor;

        /// <summary>Tiles already read during the current search: one occupancy read per tile per search.</summary>
        private readonly Dictionary<Vector2Int, byte> _seen = new();

        /// <summary>The sides glass panes close, of the tiles read during the current search that have any.</summary>
        private readonly Dictionary<Vector2Int, byte> _paneEdges = new();

        private RectInt _bounds;
        private int _boundsVersion = -1;

        /// <param name="breaksThrough">Closed doors and windows count as passable, at <see cref="BreakTileCost"/> each.</param>
        /// <param name="extraBlocked">
        /// Tiles the caller knows are blocked beyond the tile map, read live like the map: the NPCs' furniture footprints
        /// (dragged lockers), which Navigation can't see. Null: none.
        /// </param>
        public TileNavGrid(TileMap map, ITileQueryService query, NavMode mode, bool breaksThrough = false,
            System.Func<Vector2Int, bool> extraBlocked = null, System.Func<Vector2Int, bool> opensDoor = null)
        {
            _map = map;
            _query = query;
            _mode = mode;
            _breaksThrough = breaksThrough;
            _extraBlocked = extraBlocked;
            _opensDoor = opensDoor;
        }

        public NavMode Mode => _mode;

        public bool BreaksThrough => _breaksThrough;

        public void BeginSearch()
        {
            _seen.Clear();
            _paneEdges.Clear();
            if (_boundsVersion != _map.StructureVersion)
            {
                _bounds = ComputeBounds(_map);
                _boundsVersion = _map.StructureVersion;
            }
        }

        public bool IsPassable(Vector2Int cell) => Read(cell) != Blocked;

        public float BreakCost(Vector2Int cell) => Read(cell) == Breakable ? BreakTileCost : 0f;

        public bool IsSealedBetween(Vector2Int cell, Vector2Int beside)
        {
            // The start tile is never read as passable, so read both here.
            Read(cell);
            Read(beside);
            if (_paneEdges.Count == 0)
                return false;

            Direction toward = GlassPaneRules.SideToward(beside - cell);
            return HasPane(cell, toward) || HasPane(beside, TileHelper.GetOpposite(toward));
        }

        private bool HasPane(Vector2Int cell, Direction side) =>
            _paneEdges.TryGetValue(cell, out byte edges) && (edges & GlassPaneRules.Edge(side)) != 0;

        /// <summary>One tile, read now and not remembered: the mover's check of the next steps on its path.</summary>
        public bool IsPassableNow(Vector2Int cell)
        {
            bool hasCell = _query.TryGetOccupancy(new TileCoord(_map.MapId, cell), out TileOccupancy occupancy);
            return (NavWalkability.IsPassable(hasCell, occupancy, _mode) || IsOpenable(cell, hasCell, occupancy)) && !IsExtraBlocked(cell);
        }

        /// <summary>A glass pane stands between two tiles that share a side, read now; false for tiles that share none.</summary>
        public bool IsSealedNow(Vector2Int cell, Vector2Int beside)
        {
            Vector2Int step = beside - cell;
            if (step.sqrMagnitude != 1)
                return false;

            Direction toward = GlassPaneRules.SideToward(step);
            return HasPaneNow(cell, toward) || HasPaneNow(beside, TileHelper.GetOpposite(toward));
        }

        private bool HasPaneNow(Vector2Int cell, Direction side) =>
            _query.TryGetOccupancy(new TileCoord(_map.MapId, cell), out TileOccupancy occupancy)
            && (occupancy.PaneEdges & GlassPaneRules.Edge(side)) != 0;

        // A shut door on a floor that whoever is walking can open (bots.md §2).
        private bool IsOpenable(Vector2Int cell, bool hasCell, in TileOccupancy occupancy) =>
            _opensDoor != null && hasCell && occupancy.IsDoor && !occupancy.HasWall && occupancy.HasPlenum && _opensDoor(cell);

        private bool IsExtraBlocked(Vector2Int cell) => _extraBlocked != null && _extraBlocked(cell);

        /// <summary>One tile, read now: a closed door or a window a creature could bite through.</summary>
        public bool IsBreakableNow(Vector2Int cell)
        {
            bool hasCell = _query.TryGetOccupancy(new TileCoord(_map.MapId, cell), out TileOccupancy occupancy);
            return NavWalkability.IsBreakable(hasCell, occupancy);
        }

        private byte Read(Vector2Int cell)
        {
            if (_seen.TryGetValue(cell, out byte known))
            {
                return known;
            }

            byte state = Blocked;
            if (_bounds.Contains(cell))
            {
                bool hasCell = _query.TryGetOccupancy(new TileCoord(_map.MapId, cell), out TileOccupancy occupancy);
                if (hasCell && occupancy.PaneEdges != 0)
                    _paneEdges[cell] = occupancy.PaneEdges;

                if (NavWalkability.IsPassable(hasCell, occupancy, _mode) || IsOpenable(cell, hasCell, occupancy))
                {
                    state = IsExtraBlocked(cell) ? Blocked : Open;
                }
                else if (_breaksThrough && NavWalkability.IsBreakable(hasCell, occupancy))
                {
                    state = Breakable;
                }
            }

            _seen[cell] = state;
            return state;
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
