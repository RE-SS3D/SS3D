using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// The tile maps in play, by id: the station is <see cref="StationId"/>, every shuttle has its own. Maps never merge, so
    /// the same coordinates on two of them are two tiles. On a remote client it also puts each spawned tile object into the
    /// map it names, keeping it until that map is there: a spawn can come before its map.
    /// </summary>
    public sealed class TileMapRegistry
    {
        public const int StationId = 0;

        private readonly Dictionary<int, TileMap> _maps = new();
        private readonly List<PlacedTileObject> _pendingClientPlaced = new();
        private readonly List<ITileMutationObserver> _observers = new();
        private int _goneVersions;

        public TileMapRegistry()
        {
            Chart = new TileChart(this);
        }

        public Dictionary<int, TileMap>.ValueCollection All => _maps.Values;

        public int Count => _maps.Count;

        /// <summary>Where every map's tiles lie in the textures of tiles the shaders read.</summary>
        public TileChart Chart { get; }

        /// <summary>Where a docked shuttle's map is joined to the station's.</summary>
        public TileSeams Seams { get; } = new();

        /// <summary>Only goes up, with every map's <see cref="TileMap.StructureVersion"/> and with each map that goes, for what is kept until a tile changes anywhere.</summary>
        public int StructureVersion
        {
            get
            {
                int version = _goneVersions;
                foreach (TileMap map in _maps.Values)
                    version += map != null ? map.StructureVersion : 0;
                return version;
            }
        }

        public bool TryGet(int mapId, out TileMap map) => _maps.TryGetValue(mapId, out map) && map != null;

        /// <summary>
        /// The map beside the station with floor (a plenum) under <paramref name="world"/>. Over a hole in a shuttle's hull,
        /// and beside it, there is none: that is the station's space.
        /// </summary>
        public bool TryGetUnder(Vector3 world, out TileMap under)
        {
            foreach (TileMap map in _maps.Values)
            {
                if (map == null || map.Frame.IsWorld)
                    continue;

                if (HasFloor(map, map.Frame.ToMap(world)))
                {
                    under = map;
                    return true;
                }
            }

            under = null;
            return false;
        }

        /// <summary>
        /// The map beside the station that <paramref name="world"/> is over or next to: the one with floor there, else the one
        /// with the most floor in the eight tiles around it, if that is more than the station has.
        /// </summary>
        public bool TryGetHull(Vector3 world, out TileMap hull)
        {
            if (TryGetUnder(world, out hull))
                return true;

            // Asked for every loose item in a blast: over the station's floor there is nothing to weigh.
            if (_maps.Count <= 1 || (TryGet(StationId, out TileMap station) && HasFloor(station, world)))
                return false;

            int most = station != null ? FloorsAround(station, world) : 0;
            foreach (TileMap map in _maps.Values)
            {
                if (map == null || map.Frame.IsWorld)
                    continue;

                int floors = FloorsAround(map, map.Frame.ToMap(world));
                if (floors > most)
                {
                    most = floors;
                    hull = map;
                }
            }

            return hull != null;
        }

        /// <summary>Whether <paramref name="map"/> has floor (a plenum) at a position in its own coordinates.</summary>
        public static bool HasFloor(TileMap map, Vector3 position)
        {
            Vector2Int cell = TileCoord.At(position, map.MapId).Grid;
            return map.TryGetTileLocation(TileLayer.Plenum, new Vector3(cell.x, 0f, cell.y), out ITileLocation floor)
                && !floor.IsFullyEmpty();
        }

        private static int FloorsAround(TileMap map, Vector3 position)
        {
            int floors = 0;
            for (int x = -1; x <= 1; x++)
            {
                for (int z = -1; z <= 1; z++)
                {
                    if ((x != 0 || z != 0) && HasFloor(map, position + new Vector3(x, 0f, z)))
                        floors++;
                }
            }

            return floors;
        }

        /// <summary>
        /// The map beside the station whose root <paramref name="part"/> hangs under. What is built on a shuttle does from its
        /// spawn on, also on a client whose tiles there haven't all arrived.
        /// </summary>
        public bool TryGetHolding(Transform part, out TileMap holding)
        {
            foreach (TileMap map in _maps.Values)
            {
                if (map != null && !map.Frame.IsWorld && part.IsChildOf(map.Frame.Root))
                {
                    holding = map;
                    return true;
                }
            }

            holding = null;
            return false;
        }

        public void Add(TileMap map)
        {
            if (TryGet(map.MapId, out TileMap there))
                throw new InvalidOperationException($"Map id {map.MapId} is taken by {there.name}.");

            _maps[map.MapId] = map;
            Chart.Invalidate();
            foreach (ITileMutationObserver observer in _observers)
                map.RegisterMutationObserver(observer);
        }

        /// <summary>
        /// Tells <paramref name="observer"/> of every map's tiles, also of maps added later, until <see cref="RemoveObserver"/>.
        /// One that watches only the station registers with <see cref="TileSubSystem.RegisterTileMutationObserver"/>.
        /// </summary>
        public void AddObserver(ITileMutationObserver observer)
        {
            if (_observers.Contains(observer))
                return;

            _observers.Add(observer);
            foreach (TileMap map in _maps.Values)
            {
                if (map != null)
                    map.RegisterMutationObserver(observer);
            }
        }

        public void RemoveObserver(ITileMutationObserver observer)
        {
            _observers.Remove(observer);
            foreach (TileMap map in _maps.Values)
            {
                if (map != null)
                    map.UnregisterMutationObserver(observer);
            }
        }

        public void Remove(int mapId)
        {
            if (_maps.TryGetValue(mapId, out TileMap map))
                _goneVersions += 1 + (ReferenceEquals(map, null) ? 0 : map.StructureVersion);
            _maps.Remove(mapId);
            Seams.CutAll(mapId);
            Chart.Invalidate();
            Chart.Publish();
            foreach (ITileMutationObserver observer in _observers)
                observer.OnMapRemoved(mapId);
        }

        public void AddClientPlaced(PlacedTileObject placed)
        {
            if (TryGet(placed.MapId, out TileMap map))
                map.AddClientPlacedObject(placed);
            else if (!_pendingClientPlaced.Contains(placed))
                _pendingClientPlaced.Add(placed);
        }

        public void RemoveClientPlaced(PlacedTileObject placed)
        {
            _pendingClientPlaced.Remove(placed);
            if (TryGet(placed.MapId, out TileMap map))
                map.RemoveClientPlacedObject(placed);
        }

        /// <summary>Puts what waited for <paramref name="map"/> into it.</summary>
        public void FlushClientPlaced(TileMap map)
        {
            List<PlacedTileObject> waited = _pendingClientPlaced.FindAll(placed => placed != null && placed.MapId == map.MapId);
            _pendingClientPlaced.RemoveAll(placed => placed == null || placed.MapId == map.MapId);
            foreach (PlacedTileObject placed in waited)
                map.AddClientPlacedObject(placed);
        }
    }
}
