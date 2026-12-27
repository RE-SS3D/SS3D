using System.Collections.Generic;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Which airlocks are in reach of each tile. A door doesn't move on its own map, so its tiles are worked out once, when it
    /// is built, and whoever walks about only looks up the tile they are on. Each map has its tiles in its own coordinates,
    /// so those of a shuttle's doors hold while it flies.
    /// </summary>
    internal sealed class AirLockDoorMap
    {
        private readonly CellMap<List<AirLockOpener>> _byTile = new();
        private readonly Dictionary<AirLockOpener, List<TileCoord>> _tilesOf = new();
        private readonly List<AirLockOpener> _unplaced = new();
        private readonly Dictionary<int, int> _doorsOnMap = new();
        private readonly List<(int MapId, MapFrame Frame)> _frames = new();

        public int Count => _tilesOf.Count;

        public bool Contains(AirLockOpener door) => _tilesOf.ContainsKey(door);

        /// <summary>The door joins at the next <see cref="Refresh"/>: one just spawned isn't in the physics scene yet.</summary>
        public void Add(AirLockOpener door)
        {
            _tilesOf.Add(door, new List<TileCoord>());
            _unplaced.Add(door);
        }

        public void Remove(AirLockOpener door)
        {
            if (!_tilesOf.Remove(door, out List<TileCoord> tiles))
                return;

            _unplaced.Remove(door);
            if (tiles.Count == 0)
                return;

            foreach (TileCoord tile in tiles)
            {
                List<AirLockOpener> doors = _byTile[tile];
                doors.Remove(door);
                if (doors.Count == 0)
                    _byTile.Remove(tile);
            }

            int mapId = tiles[0].MapId;
            if (--_doorsOnMap[mapId] == 0)
                _doorsOnMap.Remove(mapId);
        }

        public void Clear()
        {
            _byTile.Clear();
            _tilesOf.Clear();
            _unplaced.Clear();
            _doorsOnMap.Clear();
            _frames.Clear();
        }

        /// <summary>Places the doors built since the last call and reads where each map with doors lies now. Once before a round of <see cref="Collect"/>.</summary>
        public void Refresh()
        {
            if (_unplaced.Count > 0)
            {
                Physics.SyncTransforms();
                foreach (AirLockOpener door in _unplaced)
                    Place(door);
                _unplaced.Clear();
            }

            _frames.Clear();
            foreach (int mapId in _doorsOnMap.Keys)
                _frames.Add((mapId, TileMaps.FrameOf(mapId)));
        }

        /// <summary>
        /// Adds the doors that something within <paramref name="extra"/> metres of <paramref name="world"/> may be in reach of,
        /// whichever map they are on. None in reach is left out; a door may be there more than once.
        /// </summary>
        public void Collect(Vector3 world, float extra, List<AirLockOpener> results)
        {
            foreach ((int mapId, MapFrame frame) in _frames)
            {
                Vector3 here = frame.ToMap(world);
                Vector3 round = new(extra, 0f, extra);
                Vector2Int min = TileCoord.At(here - round, mapId).Grid;
                Vector2Int max = TileCoord.At(here + round, mapId).Grid;
                for (int x = min.x; x <= max.x; x++)
                {
                    for (int y = min.y; y <= max.y; y++)
                    {
                        if (_byTile.TryGetValue(new TileCoord(mapId, x, y), out List<AirLockOpener> doors))
                            results.AddRange(doors);
                    }
                }
            }
        }

        private void Place(AirLockOpener door)
        {
            if (door == null || !door.TryGetProximity(out Bounds volume, out float reach))
                return;

            int mapId = TileMaps.TileOf(door.transform).MapId;
            Bounds box = TileMaps.FrameOf(mapId).ToMap(volume);
            box.Expand(reach * 2f);
            Vector2Int min = TileCoord.At(box.min, mapId).Grid;
            Vector2Int max = TileCoord.At(box.max, mapId).Grid;
            List<TileCoord> tiles = _tilesOf[door];
            for (int x = min.x; x <= max.x; x++)
            {
                for (int y = min.y; y <= max.y; y++)
                {
                    TileCoord tile = new(mapId, x, y);
                    tiles.Add(tile);
                    if (!_byTile.TryGetValue(tile, out List<AirLockOpener> doors))
                        _byTile[tile] = doors = new List<AirLockOpener>(2);
                    doors.Add(door);
                }
            }

            _doorsOnMap[mapId] = _doorsOnMap.GetValueOrDefault(mapId) + 1;
        }
    }
}
