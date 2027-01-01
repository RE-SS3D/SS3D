using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using SS3D.Utils;
using UnityEngine;

namespace SS3D.Systems.Director
{
    /// <summary>Server: a wall or window of the station with space outside it and a room behind it.</summary>
    public readonly struct HullSpot
    {
        public HullSpot(TileCoord hull, Vector2Int inward, bool isWindow, int outside)
        {
            Hull = hull;
            Outside = outside;
            Inward = inward;
            IsWindow = isWindow;
        }

        public TileCoord Hull { get; }

        /// <summary>The way in, a cardinal step.</summary>
        public Vector2Int Inward { get; }

        public bool IsWindow { get; }

        /// <summary>Tiles of open space straight out from it to just past the map's edge.</summary>
        public int Outside { get; }

        /// <summary>The tile of the room behind it.</summary>
        public TileCoord Behind => Hull.Offset(Inward);
    }

    /// <summary>Server: finds places on the hull by <see cref="DustLine"/>s in from beyond the map's edge.</summary>
    public sealed class StationHull
    {
        private static readonly Vector2Int[] Ways = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };

        private readonly ITileQueryService _query;
        private readonly Vector2Int _min;
        private readonly Vector2Int _max;
        private readonly List<(Vector2Int From, Vector2Int Way)> _lines = new();
        private readonly List<StructuralHitTarget> _pieces = new();
        private readonly List<TileCoord> _protected = StationRooms.Protected();
        private readonly List<(TileCoord Tile, float Integrity)> _apcs = WorkingApcs();

        private StationHull(ITileQueryService query, TileMap station)
        {
            _query = query;
            TileChart.TryGetBounds(station, out RectInt built);
            _min = built.min;
            _max = built.max;
            foreach (Vector2Int way in Ways)
            {
                bool vertical = way.x == 0;
                for (int i = vertical ? _min.x : _min.y; i < (vertical ? _max.x : _max.y); i++)
                {
                    int start = way.x + way.y > 0 ? (vertical ? _min.y : _min.x) - 1 : vertical ? _max.y : _max.x;
                    _lines.Add((vertical ? new Vector2Int(i, start) : new Vector2Int(start, i), way));
                }
            }
        }

        /// <summary>Null while there is no station.</summary>
        public static StationHull Read() =>
            SubSystems.TryGet(out TileSubSystem tiles) && tiles.QueryService != null
            && TileMaps.MapWithId(TileMapRegistry.StationId) is { ChunkCount: > 0 } station
                ? new StationHull(tiles.QueryService, station)
                : null;

        /// <summary>Whether the wall or window on <paramref name="tile"/> stands whole and keeps the air in.</summary>
        public static bool IsSealed(TileCoord tile) =>
            SubSystems.TryGet(out TileSubSystem tiles) && tiles.QueryService != null
            && tiles.QueryService.TryGetOccupancy(tile, out TileOccupancy occupancy) && IsHull(occupancy);

        /// <summary>Nothing built there, or beyond the map.</summary>
        public bool IsSpace(TileCoord tile) => TileAt(tile.Grid) == HullTile.Space;

        /// <summary>
        /// The first spot met by a line that goes <paramref name="inward"/>, lines taken in a random order, where a blast of
        /// <paramref name="yield"/> behind the hull breaks no APC: nobody can repair one yet (event-director.md §10).
        /// </summary>
        public bool TryFind(System.Random random, Vector2Int inward, float yield, float falloff, out HullSpot spot)
        {
            _lines.Shuffle(random);
            foreach ((Vector2Int from, Vector2Int way) in _lines)
            {
                if (way == inward && TryLine(from, way, out spot) && SparesApcs(spot, yield, falloff))
                {
                    return true;
                }
            }

            spot = default;
            return false;
        }

        /// <summary>The ways in with at least <paramref name="fewest"/> spots that <see cref="TryFind"/> could give.</summary>
        public List<Vector2Int> WaysIn(int fewest, float yield, float falloff)
        {
            Dictionary<Vector2Int, int> spots = new();
            foreach ((Vector2Int from, Vector2Int way) in _lines)
            {
                if (TryLine(from, way, out HullSpot spot) && SparesApcs(spot, yield, falloff))
                {
                    spots[way] = spots.GetValueOrDefault(way) + 1;
                }
            }

            List<Vector2Int> ways = new();
            foreach (Vector2Int way in Ways)
            {
                if (spots.GetValueOrDefault(way) >= fewest)
                {
                    ways.Add(way);
                }
            }

            return ways;
        }

        /// <summary>Every window a line in from space meets first.</summary>
        public List<HullSpot> Windows()
        {
            List<HullSpot> windows = new();
            foreach ((Vector2Int from, Vector2Int way) in _lines)
            {
                if (TryLine(from, way, out HullSpot spot) && spot.IsWindow)
                {
                    windows.Add(spot);
                }
            }

            return windows;
        }

        private static List<(TileCoord Tile, float Integrity)> WorkingApcs()
        {
            List<(TileCoord Tile, float Integrity)> apcs = new();
            if (SubSystems.TryGet(out AreaSubSystem areas))
            {
                foreach (AreaRecord room in areas.GetAllAreas())
                {
                    if (room.Apc is Component apc && apc != null && apc.TryGetComponent(out BreakableDevice casing) && !casing.IsBroken)
                    {
                        apcs.Add((room.Apc.OriginTile, casing.Integrity));
                    }
                }
            }

            return apcs;
        }

        private bool SparesApcs(in HullSpot spot, float yield, float falloff)
        {
            foreach ((TileCoord tile, float integrity) in _apcs)
            {
                if (tile.MapId == spot.Behind.MapId
                    && BlastResolutionService.MostForceAt(yield, falloff, tile.Grid - spot.Behind.Grid) >= integrity)
                {
                    return false;
                }
            }

            return true;
        }

        private bool TryLine(Vector2Int from, Vector2Int way, out HullSpot spot)
        {
            spot = default;
            int length = Math.Abs(way.x) * (_max.x - _min.x) + Math.Abs(way.y) * (_max.y - _min.y) + 2;
            if (!DustLine.TryTrace(from, way, length, TileAt, out Vector2Int hull))
            {
                return false;
            }

            TileCoord tile = new(TileMapRegistry.StationId, hull);
            if (StationRooms.IsProtected(tile, _protected))
            {
                return false;
            }

            StructuralHitResolver.CollectPieces(_query, tile, _pieces);
            if (_pieces.Count == 0 || !_query.TryGetOccupancy(tile, out TileOccupancy occupancy))
            {
                return false;
            }

            spot = new HullSpot(tile, way, occupancy.IsWindow, Math.Abs(hull.x - from.x) + Math.Abs(hull.y - from.y));
            return true;
        }

        // A girder and an empty window frame stand in the way too, but there is a hole there already.
        private static bool IsHull(in TileOccupancy occupancy) => occupancy.HasWall && occupancy.IsAirtight;

        private HullTile TileAt(Vector2Int cell)
        {
            TileCoord tile = new(TileMapRegistry.StationId, cell);
            if (!_query.TryGetOccupancy(tile, out TileOccupancy occupancy) || (!occupancy.HasPlenum && !occupancy.HasTurf))
            {
                return HullTile.Space;
            }

            if (IsHull(occupancy))
            {
                return HullTile.Hull;
            }

            return occupancy.HasPlenum && !occupancy.IsBarrier && StationRooms.TryRoom(tile, out _) ? HullTile.Room : HullTile.Other;
        }
    }
}
