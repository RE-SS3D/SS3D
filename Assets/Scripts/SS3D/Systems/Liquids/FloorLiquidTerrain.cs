using System.Collections.Generic;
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

        /// <summary>The wind over a tile, in metres per second: x along +X, y along +Z. A floor drain's pull counts as wind.</summary>
        Vector2 WindAt(TileCoord tile);
    }

    /// <summary>
    /// The station's tilemap as liquid sees it, by atmos's rules: a wall or window closes a tile, a tile with no plenum is
    /// space, and an edge is shut where either tile blocks it (a closed door blocks all four of its own).
    /// </summary>
    internal sealed class TileFloorLiquidTerrain : IFloorLiquidTerrain, ITileMutationObserver
    {
        // Passes a remembered tile lasts at most: the map's reports drop a changed tile at once, and this catches a change
        // it didn't report. Each pass forgets a tenth of them, so none are looked up all at once.
        private const int RememberedPasses = 10;

        private readonly TileSubSystem _tiles;

        // The tiles recheck passes looked up (Remember), until the map reports a change on or beside one. A recheck asks
        // after every wet tile and the tiles round it, up to 45 times a tile, and a wall's lookup works out how it joins the
        // walls round it: a flood's took 20 ms. A remembered one touches nothing of Unity's.
        private readonly Dictionary<TileCoord, (bool Found, TileOccupancy Occupancy)> _remembered = new();
        private readonly HashSet<TileCoord> _changed = new();
        private readonly List<TileCoord> _stale = new();
        private ITileQueryService _rememberingIn;
        private TileMap _watched;
        private int _pass;

        public TileFloorLiquidTerrain(TileSubSystem tiles)
        {
            _tiles = tiles;
        }

        /// <summary>
        /// Looks each tile up once until <see cref="Forget"/>, for a pass over every wet tile in which the map can't change,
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
                    map.RegisterMutationObserver(this);
                }

                _watched = map;
            }

            _stale.Clear();
            foreach (TileCoord changed in _changed)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        _stale.Add(new TileCoord(changed.MapId, changed.Grid.x + dx, changed.Grid.y + dz));
                    }
                }
            }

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

        /// <summary>Stops listening to the map and forgets every tile (the server stopped, or the map was replaced).</summary>
        public void StopWatching()
        {
            if (_watched != null)
            {
                _watched.UnregisterMutationObserver(this);
            }

            _watched = null;
            _remembered.Clear();
            _changed.Clear();
        }

        void ITileMutationObserver.OnTilePlaced(ITileOccupant occupant, TileCoord coord) => _changed.Add(coord);

        // Reported before the tile goes, but read again only at the next pass, by when it has.
        void ITileMutationObserver.OnTileCleared(ITileOccupant occupant, TileCoord coord, TileLayer layer) => _changed.Add(coord);

        void ITileMutationObserver.OnChunkCreated(TileChunkRef chunk) => _remembered.Clear();

        void ITileMutationObserver.OnTileStateChanged(TileCoord coord) => _changed.Add(coord);

        public FloorLiquidTileKind KindAt(TileCoord tile)
        {
            if (!TryGetOccupancy(tile, out TileOccupancy occupancy))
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
            if (_rememberingIn == null && (_tiles == null || _tiles.QueryService == null))
            {
                return false;
            }

            // Edge bits run N, E, S, W: the same order as the sides here.
            if (TryGetOccupancy(tile, out TileOccupancy own) && (own.BlockedEdges & (1 << side)) != 0)
            {
                return false;
            }

            TileCoord next = FloorLiquidTiles.Beside(tile, side);
            return !TryGetOccupancy(next, out TileOccupancy other) || (other.BlockedEdges & (1 << ((side + 2) % 4))) == 0;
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

        public Vector2 WindAt(TileCoord tile)
        {
            if (!SubSystems.TryGet(out AtmosSubSystem atmos) || atmos.Simulation == null)
            {
                return FloorDrain.PullAt(tile, this);
            }

            Vector3 wind = AtmosWind.Sample(atmos.Simulation, tile);
            return new Vector2(wind.x, wind.z) + FloorDrain.PullAt(tile, this);
        }
    }
}
