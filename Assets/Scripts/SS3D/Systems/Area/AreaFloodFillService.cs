using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Area
{
    /// <summary>
    /// Floods rooms out from their APCs, each on its APC's own map: a room never crosses from the station to a shuttle. The
    /// station's rooms can be painted instead, and are then left alone here; a shuttle's never are.
    /// </summary>
    public sealed class AreaFloodFillService
    {
        private static readonly Direction[] CardinalDirections =
        {
            Direction.North,
            Direction.East,
            Direction.South,
            Direction.West,
        };

        private readonly TileMap _map;
        private readonly ITileQueryService _query;
        private readonly TileMapRegistry _maps;

        /// <param name="maps">Every map in play; none for the station alone.</param>
        public AreaFloodFillService(TileMap station, ITileQueryService query, TileMapRegistry maps = null)
        {
            _map = station;
            _query = query;
            _maps = maps;
        }

        /// <summary>
        /// Every room anew: clears the tiles and floods from each APC in a fixed order. <paramref name="startRoom"/> makes the
        /// room of an APC that has none.
        /// </summary>
        public void FloodRooms(IReadOnlyList<IAreaApcOrigin> apcs, AreaRegistry registry, bool stationPainted,
            Func<IAreaApcOrigin, AreaId> startRoom)
        {
            foreach (TileMap map in FloodedMaps(stationPainted))
                map.ClearAllAreaIds();

            var claimedTiles = new HashSet<TileCoord>();
            foreach (IAreaApcOrigin apc in apcs
                .Where(apc => !stationPainted || apc.OriginTile.MapId != _map.MapId)
                .OrderBy(apc => apc.OriginTile.MapId)
                .ThenBy(apc => apc.OriginTile.Grid.x)
                .ThenBy(apc => apc.OriginTile.Grid.y)
                .ToList())
            {
                AreaId areaId = registry.TryGetApcArea(apc, out AreaId known) ? known : startRoom(apc);
                FloodFromApc(apc, areaId, claimedTiles);
            }

            AssignDoorTileAreas(stationPainted);
        }

        /// <summary>Floods one more APC's room into what the rooms on its map leave free.</summary>
        public void FloodRoom(IAreaApcOrigin apc, AreaId areaId, bool stationPainted)
        {
            FloodFromApc(apc, areaId, ClaimedByOthers(areaId, apc.OriginTile.MapId));
            AssignDoorTileAreas(stationPainted);
        }

        public void FloodFromApc(IAreaApcOrigin apc, AreaId areaId, HashSet<TileCoord> claimedTiles)
        {
            if (apc == null || areaId.IsNone)
                return;

            IReadOnlyList<TileCoord> seeds = CollectFloodSeeds(apc);
            if (seeds.Count == 0 || !TryGetMap(apc.OriginTile.MapId, out TileMap map))
                return;

            var queue = new Queue<TileCoord>();
            foreach (TileCoord seed in seeds)
                queue.Enqueue(seed);

            while (queue.Count > 0)
            {
                TileCoord current = queue.Dequeue();

                if (claimedTiles.Contains(current))
                    continue;

                map.TryGetAreaId(current, out ushort existingAreaId);

                if (existingAreaId != AreaId.None && existingAreaId != areaId.Value)
                    continue;

                if (!AreaBoundaryEvaluator.IsWalkable(_query, current))
                    continue;

                map.TrySetAreaId(current, areaId.Value);
                claimedTiles.Add(current);

                foreach (Direction direction in CardinalDirections)
                {
                    TileCoord neighbour = OffsetCardinal(current, direction);
                    if (claimedTiles.Contains(neighbour))
                        continue;

                    map.TryGetAreaId(neighbour, out ushort neighbourAreaId);
                    if (AreaBoundaryEvaluator.BlocksAreaExpansion(current, neighbour, _query, areaId, neighbourAreaId))
                        continue;

                    queue.Enqueue(neighbour);
                }
            }

        }

        /// <summary>A door's tile takes the room of a neighbour. Not on the station once it is painted.</summary>
        public void AssignDoorTileAreas(bool stationPainted = false)
        {
            foreach (TileMap map in FloodedMaps(stationPainted))
            foreach (TileChunk chunk in map.GetAllChunks())
            {
                for (int x = 0; x < TileChunk.ChunkSize; x++)
                {
                    for (int y = 0; y < TileChunk.ChunkSize; y++)
                    {
                        TileCoord coord = TileCoord.At(chunk.GetWorldPosition(x, y), map.MapId);

                        if (!AreaBoundaryEvaluator.IsTurfDoor(_query, coord))
                            continue;

                        if (!TryGetFirstNeighbourAreaId(map, coord, out ushort neighbourAreaId))
                            continue;

                        map.TrySetAreaId(coord, neighbourAreaId);
                    }
                }
            }
        }

        public void ClearAreaTiles(AreaId areaId)
        {
            if (areaId.IsNone)
                return;

            foreach (TileMap map in FloodedMaps(stationPainted: false))
            foreach (TileChunk chunk in map.GetAllChunks())
            {
                for (int x = 0; x < TileChunk.ChunkSize; x++)
                {
                    for (int y = 0; y < TileChunk.ChunkSize; y++)
                    {
                        if (chunk.GetAreaId(x, y) == areaId.Value)
                            chunk.SetAreaId(x, y, AreaId.None);
                    }
                }
            }
        }

        private bool TryGetMap(int mapId, out TileMap map)
        {
            if (_maps != null)
                return _maps.TryGet(mapId, out map);

            map = _map;
            return map != null && map.MapId == mapId;
        }

        private IEnumerable<TileMap> FloodedMaps(bool stationPainted)
        {
            IEnumerable<TileMap> maps = _maps != null ? _maps.All : (IEnumerable<TileMap>)new[] { _map };
            return maps.Where(map => map != null && (!stationPainted || map != _map));
        }

        private HashSet<TileCoord> ClaimedByOthers(AreaId areaId, int mapId)
        {
            var claimed = new HashSet<TileCoord>();
            if (!TryGetMap(mapId, out TileMap map))
                return claimed;

            foreach (TileChunk chunk in map.GetAllChunks())
            {
                for (int x = 0; x < TileChunk.ChunkSize; x++)
                {
                    for (int y = 0; y < TileChunk.ChunkSize; y++)
                    {
                        ushort other = chunk.GetAreaId(x, y);
                        if (other != AreaId.None && other != areaId.Value)
                            claimed.Add(TileCoord.At(chunk.GetWorldPosition(x, y), mapId));
                    }
                }
            }

            return claimed;
        }

        private IReadOnlyList<TileCoord> CollectFloodSeeds(IAreaApcOrigin apc)
        {
            var seeds = new List<TileCoord>();
            TileCoord roomTile = AreaDeviceTileResolver.GetApcRoomTile(apc, _query);
            if (AreaBoundaryEvaluator.IsWalkable(_query, roomTile)) seeds.Add(roomTile);
            return seeds;
        }

        private static bool TryGetFirstNeighbourAreaId(TileMap map, TileCoord coord, out ushort areaId)
        {
            areaId = AreaId.None;

            foreach (Direction direction in CardinalDirections)
            {
                TileCoord neighbour = OffsetCardinal(coord, direction);
                if (!map.TryGetAreaId(neighbour, out ushort neighbourAreaId) || neighbourAreaId == AreaId.None)
                    continue;

                areaId = neighbourAreaId;
                return true;
            }

            return false;
        }

        private static TileCoord OffsetCardinal(TileCoord coord, Direction direction)
        {
            (int dx, int dz) = direction switch
            {
                Direction.North => (0, 1),
                Direction.East => (1, 0),
                Direction.South => (0, -1),
                Direction.West => (-1, 0),
                _ => (0, 0),
            };

            return new TileCoord(coord.MapId, coord.Grid.x + dx, coord.Grid.y + dz);
        }
    }
}
