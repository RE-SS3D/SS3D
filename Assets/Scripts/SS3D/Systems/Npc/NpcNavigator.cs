using SS3D.Core;
using SS3D.Systems.Navigation;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// Server: paths for every NPC, under a budget of <see cref="MaxSearchesPerTick"/> search a tick; an NPC that misses
    /// out asks again next tick. Binds to the current map lazily and again when a new map replaces it. Walker grids add
    /// <see cref="NpcFootprints"/>, so a dragged locker blocks from the tick it arrives. A roller goes across the whole station,
    /// so its searches are long ones, spread over ticks (<see cref="FarPathSearch"/>).
    /// </summary>
    public sealed class NpcNavigator
    {
        /// <summary>One a tick: a carp chasing re-paths every 1.5 s, so 30 carp ask about 20 times a second.</summary>
        public const int MaxSearchesPerTick = 1;

        private readonly GridPathfinder _finder = new();
        private readonly FarPathSearch _farSearch = new();
        private readonly Dictionary<(NavMode, bool, System.Func<Vector2Int, bool>), TileNavGrid> _grids = new();
        private TileMap _boundMap;
        private ITileQueryService _query;
        private int _searchesLeft = MaxSearchesPerTick;
        private WalkerArea _walkerArea;

        public ITileQueryService Query => Bind() ? _query : null;

        public void BeginTick()
        {
            _searchesLeft = MaxSearchesPerTick;
            if (Bind())
            {
                _farSearch.Tick();
            }
        }

        /// <summary>
        /// Searches when the budget allows. Returns false when it doesn't (try next tick); otherwise
        /// <paramref name="result"/> says how the search went.
        /// </summary>
        /// <param name="breaksThrough">Closed doors and windows count as a way through, at a cost (npcs.md §5).</param>
        public bool TryFindPath(NavMode mode, Vector2Int start, Vector2Int goal, List<Vector2Int> path, out NavResult result,
            bool breaksThrough = false, System.Func<Vector2Int, bool> opensDoor = null)
        {
            result = NavResult.NoPath;
            if (!Bind())
            {
                return false;
            }

            if (mode == NavMode.Roller)
            {
                return _farSearch.TryFindPath(Grid(mode, breaksThrough, opensDoor), start, goal, path, out result);
            }

            if (_searchesLeft <= 0)
            {
                return false;
            }

            _searchesLeft--;
            result = _finder.FindPath(Grid(mode, breaksThrough, opensDoor), start, goal, path);
            return true;
        }

        /// <summary>One tile as it is right now: a door may have shut on the path since it was found.</summary>
        /// <summary>Passable as the tile stands; with <paramref name="opensDoor"/>, a shut door it can open counts too.</summary>
        public bool IsPassableNow(NavMode mode, Vector2Int cell, System.Func<Vector2Int, bool> opensDoor = null) =>
            Bind() && Grid(mode, false, opensDoor).IsPassableNow(cell);

        /// <summary>A glass pane stands between two tiles that share a side, right now.</summary>
        public bool IsSealedNow(Vector2Int cell, Vector2Int beside) => Bind() && Grid(NavMode.Walker, false, null).IsSealedNow(cell, beside);

        /// <summary>A closed door or a window, right now, that a creature could bite through.</summary>
        public bool IsBreakableNow(NavMode mode, Vector2Int cell) => Bind() && Grid(mode, false, null).IsBreakableNow(cell);

        /// <summary>A door stands on <paramref name="cell"/> right now, open or shut.</summary>
        public bool IsDoorNow(Vector2Int cell) =>
            Bind() && _query.TryGetOccupancy(new TileCoord(_boundMap.MapId, cell), out TileOccupancy occupancy) && occupancy.IsDoor;

        /// <summary>The tiles as a walker's local step reads them (<see cref="NpcLocalStep"/>).</summary>
        public INpcArea Walkers => _walkerArea ??= new WalkerArea(this);

        /// <summary>The live map's tile for <paramref name="cell"/>; false with no map.</summary>
        public bool TryGetTile(Vector2Int cell, out TileCoord coord)
        {
            coord = default;
            if (!Bind())
            {
                return false;
            }

            coord = new TileCoord(_boundMap.MapId, cell);
            return true;
        }

        public Vector2Int ToCell(Vector3 world) => TileCoord.At(world, TileMapRegistry.StationId).Grid;

        public Vector3 ToWorld(Vector2Int cell) => new(cell.x, 0f, cell.y);

        /// <summary>Whether the tile under <paramref name="world"/> has a floor (a corpse sinks to it).</summary>
        public bool HasFloor(Vector3 world) =>
            Bind() && _query.TryGetOccupancy(TileCoord.At(world, _boundMap.MapId), out TileOccupancy occupancy) && occupancy.HasPlenum;

        private TileNavGrid Grid(NavMode mode, bool breaksThrough, System.Func<Vector2Int, bool> opensDoor)
        {
            if (!_grids.TryGetValue((mode, breaksThrough, opensDoor), out TileNavGrid grid))
            {
                // A walker also goes round movable furniture where it stands now, which the tile map can't say.
                int mapId = _boundMap.MapId;
                System.Func<Vector2Int, bool> extraBlocked = mode != NavMode.Flyer
                    ? tile => NpcFootprints.IsBlocked(new TileCoord(mapId, tile), mode)
                    : null;
                grid = new TileNavGrid(_boundMap, _query, mode, breaksThrough, extraBlocked, opensDoor);
                _grids.Add((mode, breaksThrough, opensDoor), grid);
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
                _farSearch.Reset();
            }

            return true;
        }

        private sealed class WalkerArea : INpcArea
        {
            private readonly NpcNavigator _navigator;

            public WalkerArea(NpcNavigator navigator) => _navigator = navigator;

            public bool CanStand(Vector2Int cell) => _navigator.IsPassableNow(NavMode.Walker, cell);

            public bool IsDoor(Vector2Int cell) => _navigator.IsDoorNow(cell);

            public bool IsSealed(Vector2Int cell, Vector2Int beside) => _navigator.IsSealedNow(cell, beside);
        }
    }
}
