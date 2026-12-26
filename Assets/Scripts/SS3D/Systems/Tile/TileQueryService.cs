using SS3D.Systems.Area;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Server-side read-only facade over the tile maps: each coordinate is looked up on the map it names.
    /// </summary>
    public sealed class TileQueryService : ITileQueryService
    {
        private readonly TileMap _map;
        private readonly TileMapRegistry _maps;

        // TryGetOccupancy runs per body per health tick and per atmos cell rebuild; one reused buffer, main thread only.
        private readonly ITileLocation[] _locations = new ITileLocation[TileHelper.GetTileLayers().Length];

        /// <param name="map">The station, or the only map.</param>
        /// <param name="maps">Where the others are; null when there are none.</param>
        public TileQueryService(TileMap map, TileMapRegistry maps = null)
        {
            _map = map;
            _maps = maps;
        }

        private bool TryGetMap(int mapId, out TileMap map)
        {
            map = _map;
            return (map != null && map.MapId == mapId) || (_maps != null && _maps.TryGet(mapId, out map));
        }

        /// <summary>A tile in its own map's coordinates, where <see cref="TileToWorld"/> says where it is now.</summary>
        private static Vector3 Position(TileCoord coord) => new(coord.Grid.x, 0, coord.Grid.y);

        public bool TryGetOccupant(TileCoord coord, TileLayer layer, Direction dir, out ITileOccupant occupant)
        {
            occupant = null;
            if (!TryGetMap(coord.MapId, out TileMap map))
                return false;

            Vector3 position = Position(coord);
            if (!map.TryGetTileLocation(layer, position, out ITileLocation location))
                return false;

            if (!location.TryGetPlacedObject(out PlacedTileObject placed, dir))
                return false;

            occupant = placed;
            return true;
        }

        public bool TryGetOccupancy(TileCoord coord, out TileOccupancy occupancy)
        {
            occupancy = default;
            if (!TryGetMap(coord.MapId, out TileMap map))
                return false;

            Vector3 position = Position(coord);
            if (!map.TryFillTileLocations(position, _locations))
                return false;

            occupancy.HasPlenum = !_locations[(int)TileLayer.Plenum].IsFullyEmpty();
            occupancy.HasTurf = !_locations[(int)TileLayer.Turf].IsFullyEmpty();

            TileOccupancyEvaluator.Evaluate(map, _locations, ref occupancy);

            return true;
        }

        public IReadOnlyList<ITileOccupant> GetNeighbours(TileCoord coord, TileLayer layer)
        {
            var neighbours = new List<ITileOccupant>();
            if (!TryGetMap(coord.MapId, out TileMap map))
                return neighbours;

            Vector3 position = Position(coord);
            foreach (PlacedTileObject neighbour in map.GetCardinalNeighbourPlacedObjects(layer, position))
            {
                if (neighbour != null)
                    neighbours.Add(neighbour);
            }

            return neighbours;
        }

        public bool TryFindFreeTile(TileCoord near, TileLayer layer, out TileCoord free)
        {
            free = default;
            if (!TryGetMap(near.MapId, out _))
                return false;

            for (int radius = 1; radius <= 8; radius++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    for (int dz = -radius; dz <= radius; dz++)
                    {
                        if (Mathf.Abs(dx) != radius && Mathf.Abs(dz) != radius)
                            continue;

                        var candidateCoord = new TileCoord(near.MapId, near.Grid + new Vector2Int(dx, dz));

                        if (TryGetOccupant(candidateCoord, layer, Direction.North, out _))
                            continue;

                        if (!TryGetOccupancy(candidateCoord, out TileOccupancy occupancy) || !occupancy.HasPlenum)
                            continue;

                        free = candidateCoord;
                        return true;
                    }
                }
            }

            return false;
        }

        public TileCoord WorldToTile(Vector3 world)
        {
            if (_maps != null && _maps.TryGetUnder(world, out TileMap map))
                return WorldToTile(world, map.MapId);

            return WorldToTile(world, _map != null ? _map.MapId : TileMapRegistry.StationId);
        }

        public TileCoord WorldToTile(Vector3 world, int mapId)
        {
            return TileCoord.At(TryGetMap(mapId, out TileMap map) ? map.Frame.ToMap(world) : world, mapId);
        }

        public Vector3 TileToWorld(TileCoord coord)
        {
            return TryGetMap(coord.MapId, out TileMap map) ? map.Frame.ToWorld(Position(coord)) : Position(coord);
        }

        public bool TryGetAreaId(TileCoord coord, out AreaId areaId)
        {
            areaId = default;
            if (!TryGetMap(coord.MapId, out TileMap map))
                return false;

            if (!map.TryGetAreaId(coord, out ushort rawAreaId))
                return false;

            areaId = new AreaId(rawAreaId);
            return true;
        }
    }
}
