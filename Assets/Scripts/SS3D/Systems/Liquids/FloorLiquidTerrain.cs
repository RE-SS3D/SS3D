using System.Collections.Generic;
using SS3D.Systems.Tile;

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
    }

    /// <summary>The station's tilemap as liquid sees it (<see cref="FloorLiquidOccupancy"/>).</summary>
    internal sealed class TileFloorLiquidTerrain : IFloorLiquidTerrain, ITileMutationObserver
    {
        // Passes a remembered tile lasts at most (10 s, at a pass a step): the map's reports drop a changed tile at once, and
        // this catches a change it didn't report. Each pass forgets a fiftieth of them, so none are looked up all at once.
        private const int RememberedPasses = 50;

        // A tile's edges are read from the tiles beside it, and what stands on those from the ones beside them.
        private const int ReportReach = 2;

        private readonly TileSubSystem _tiles;

        // The tiles recheck passes looked up (Remember), until the map reports a change on or beside one. A recheck asks
        // after every wet tile and the tiles round it, up to 45 times a tile, and a wall's lookup works out how it joins the
        // walls round it: a flood's took 20 ms. A remembered one touches nothing of Unity's.
        private readonly Dictionary<TileCoord, (bool Found, TileOccupancy Occupancy)> _remembered = new();
        private readonly HashSet<TileCoord> _changed = new();
        private readonly List<TileCoord> _stale = new();
        private readonly HashSet<TileCoord> _near = new();
        private ITileQueryService _rememberingIn;
        private TileMap _watched;
        private int _pass;

        public TileFloorLiquidTerrain(TileSubSystem tiles)
        {
            _tiles = tiles;
        }

        /// <summary>The tiles whose edges the map's reports before this pass may have changed (<see cref="Remember"/>).</summary>
        public List<TileCoord> Reported { get; } = new();

        /// <summary>
        /// Looks each tile up once until <see cref="Forget"/>, for a pass over wet tiles in which the map can't change,
        /// and keeps it for the next pass unless the map reports it or a tile beside it changed.
        /// </summary>
        public void Remember()
        {
            TileMap map = _tiles != null ? _tiles.CurrentMap : null;
            if (map != _watched)
            {
                StopWatching();
                if (map != null)
                {
                    _tiles.Maps.AddObserver(this);
                }

                _watched = map;
            }

            _near.Clear();
            foreach (TileCoord changed in _changed)
            {
                for (int dz = -ReportReach; dz <= ReportReach; dz++)
                {
                    for (int dx = -ReportReach; dx <= ReportReach; dx++)
                    {
                        _near.Add(new TileCoord(changed.MapId, changed.Grid.x + dx, changed.Grid.y + dz));
                    }
                }
            }

            Reported.Clear();
            Reported.AddRange(_near);
            _stale.Clear();
            _stale.AddRange(_near);
            _pass = (_pass + 1) % RememberedPasses;
            foreach (TileCoord coord in _remembered.Keys)
            {
                if ((coord.GetHashCode() & int.MaxValue) % RememberedPasses == _pass)
                {
                    _stale.Add(coord);
                }
            }

            foreach (TileCoord coord in _stale)
            {
                _remembered.Remove(coord);
            }

            _changed.Clear();
            _rememberingIn = map != null ? _tiles.QueryService : null;
        }

        public void Forget()
        {
            _rememberingIn = null;
        }

        /// <summary>Stops listening to the maps and forgets every tile (the server stopped, or the map was replaced).</summary>
        public void StopWatching()
        {
            if (_watched != null)
            {
                _tiles.Maps.RemoveObserver(this);
            }

            _watched = null;
            _remembered.Clear();
            _changed.Clear();
            Reported.Clear();
        }

        void ITileMutationObserver.OnTilePlaced(ITileOccupant occupant, TileCoord coord) => _changed.Add(coord);

        // Reported before the tile goes, but read again only at the next pass, by when it has.
        void ITileMutationObserver.OnTileCleared(ITileOccupant occupant, TileCoord coord, TileLayer layer) => _changed.Add(coord);

        void ITileMutationObserver.OnChunkCreated(TileChunkRef chunk) => _remembered.Clear();

        void ITileMutationObserver.OnTileStateChanged(TileCoord coord) => _changed.Add(coord);

        // Rare enough to look every tile up again rather than pick out the gone map's.
        void ITileMutationObserver.OnMapRemoved(int mapId) => _remembered.Clear();

        public FloorLiquidTileKind KindAt(TileCoord tile)
        {
            bool found = TryGetOccupancy(tile, out TileOccupancy occupancy);
            return FloorLiquidOccupancy.KindOf(found, occupancy);
        }

        public bool IsOpen(TileCoord tile, int side)
        {
            if (_rememberingIn == null && (_tiles == null || _tiles.QueryService == null))
            {
                return false;
            }

            bool ownFound = TryGetOccupancy(tile, out TileOccupancy own);
            bool nextFound = TryGetOccupancy(FloorLiquidTiles.Beside(tile, side), out TileOccupancy next);
            return FloorLiquidOccupancy.IsOpen(ownFound, own, nextFound, next, side);
        }

        private bool TryGetOccupancy(TileCoord tile, out TileOccupancy occupancy)
        {
            if (_rememberingIn == null)
            {
                ITileQueryService query = _tiles != null ? _tiles.QueryService : null;
                occupancy = default;
                return query != null && query.TryGetOccupancy(tile, out occupancy);
            }

            if (_remembered.TryGetValue(tile, out (bool Found, TileOccupancy Occupancy) known))
            {
                occupancy = known.Occupancy;
                return known.Found;
            }

            bool found = _rememberingIn.TryGetOccupancy(tile, out occupancy);
            _remembered[tile] = (found, occupancy);
            return found;
        }
    }
}
