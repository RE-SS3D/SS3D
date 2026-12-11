using SS3D.Core;
using SS3D.Systems.Navigation;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// Server: paths for every NPC, under a budget of <see cref="MaxSearchesPerTick"/> search a tick; an NPC that misses
    /// out asks again next tick. Binds to the current map lazily and again when a new map replaces it.
    /// </summary>
    public sealed class NpcNavigator
    {
        /// <summary>One a tick: a carp chasing re-paths every 1.5 s, so 30 carp ask about 20 times a second.</summary>
        public const int MaxSearchesPerTick = 1;

        private readonly GridPathfinder _finder = new();
        private readonly Dictionary<NavMode, TileNavGrid> _grids = new();
        private TileMap _boundMap;
        private ITileQueryService _query;
        private int _searchesLeft = MaxSearchesPerTick;

        public ITileQueryService Query => Bind() ? _query : null;

        public void BeginTick() => _searchesLeft = MaxSearchesPerTick;

        /// <summary>
        /// Searches when the budget allows. Returns false when it doesn't (try next tick); otherwise
        /// <paramref name="result"/> says how the search went.
        /// </summary>
        public bool TryFindPath(NavMode mode, Vector2Int start, Vector2Int goal, List<Vector2Int> path, out NavResult result)
        {
            result = NavResult.NoPath;
            if (!Bind() || _searchesLeft <= 0)
            {
                return false;
            }

            _searchesLeft--;
            result = _finder.FindPath(Grid(mode), start, goal, path);
            return true;
        }

        /// <summary>One tile as it is right now: a door may have shut on the path since it was found.</summary>
        public bool IsPassableNow(NavMode mode, Vector2Int cell) => Bind() && Grid(mode).IsPassableNow(cell);

        public Vector2Int ToCell(Vector3 world) => TileCoord.At(world).Grid;

        public Vector3 ToWorld(Vector2Int cell) => new(cell.x, 0f, cell.y);

        /// <summary>Whether the tile under <paramref name="world"/> has a floor (a corpse sinks to it).</summary>
        public bool HasFloor(Vector3 world) =>
            Bind() && _query.TryGetOccupancy(TileCoord.At(world, _boundMap.MapId), out TileOccupancy occupancy) && occupancy.HasPlenum;

        private TileNavGrid Grid(NavMode mode)
        {
            if (!_grids.TryGetValue(mode, out TileNavGrid grid))
            {
                grid = new TileNavGrid(_boundMap, _query, mode);
                _grids.Add(mode, grid);
            }

            return grid;
        }

        private bool Bind()
        {
            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null || tiles.QueryService == null)
            {
                return false;
            }

            if (!ReferenceEquals(tiles.CurrentMap, _boundMap))
            {
                _boundMap = tiles.CurrentMap;
                _query = tiles.QueryService;
                _grids.Clear();
            }

            return true;
        }
    }
}
