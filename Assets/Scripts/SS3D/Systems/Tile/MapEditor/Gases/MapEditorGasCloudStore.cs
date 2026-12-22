using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Gases
{
    /// <summary>
    /// Server: the clouds placed in the map editor, one a tile, each a list of gases by id and their moles. A cloud floats until
    /// what was placed has been let go, and is kept after that: it is part of the map. Bookkeeping only;
    /// <see cref="MapEditorGasClouds"/> lets the gas into atmos and tells the clients.
    /// </summary>
    public sealed class MapEditorGasCloudStore
    {
        /// <summary>Moles too few to count: a cloud with less floating is let go, one with less in all is gone.</summary>
        public const float LeastMoles = 0.01f;

        private readonly Dictionary<Vector2Int, Cloud> _clouds = new();
        private readonly HashSet<Vector2Int> _changed = new();
        private readonly List<Vector2Int> _tiles = new();

        private sealed class Cloud
        {
            public Vector2Int Tile;
            public float FloorY;
            public readonly List<MapEditorGasPortion> Gases = new();

            public float Total
            {
                get
                {
                    float total = 0f;
                    foreach (MapEditorGasPortion portion in Gases)
                        total += portion.Moles;
                    return total;
                }
            }

            public bool IsReleased
            {
                get
                {
                    float floating = 0f;
                    foreach (MapEditorGasPortion portion in Gases)
                        floating += portion.Moles - portion.Released;
                    return floating < LeastMoles;
                }
            }

            public int IndexOf(string gasId) => Gases.FindIndex(portion => string.Equals(portion.GasId, gasId, StringComparison.Ordinal));

            public MapEditorGasCloud ToMap() =>
                new() { Position = new Vector3(Tile.x, FloorY, Tile.y), Gases = Gases.ToArray() };
        }

        public int Count => _clouds.Count;

        /// <summary>The tile a point lies on, as the grid has it.</summary>
        public static Vector2Int TileOf(Vector3 point) => new(Mathf.RoundToInt(point.x), Mathf.RoundToInt(point.z));

        public float MolesAt(Vector2Int tile) => _clouds.TryGetValue(tile, out Cloud cloud) ? cloud.Total : 0f;

        /// <summary>The cloud over a tile as the map keeps it. False if there is none.</summary>
        public bool TryGet(Vector2Int tile, out MapEditorGasCloud found, out bool isReleased)
        {
            bool isThere = _clouds.TryGetValue(tile, out Cloud cloud);
            found = isThere ? cloud.ToMap() : default;
            isReleased = isThere && cloud.IsReleased;
            return isThere;
        }

        /// <summary>Adds to a tile's cloud, or makes it. Returns the moles that fit in, up to a full cloud.</summary>
        public float Add(Vector2Int tile, float floorY, string gasId, float moles)
        {
            if (string.IsNullOrEmpty(gasId) || !(moles >= LeastMoles))
                return 0f;

            if (!_clouds.TryGetValue(tile, out Cloud cloud))
                cloud = new Cloud { Tile = tile, FloorY = floorY };

            float added = Mathf.Min(moles, MapEditorSubstances.MostAmount - cloud.Total);
            if (!(added >= LeastMoles))
                return 0f;

            int at = cloud.IndexOf(gasId);
            if (at < 0)
            {
                cloud.Gases.Add(new MapEditorGasPortion { GasId = gasId, Moles = added });
            }
            else
            {
                MapEditorGasPortion portion = cloud.Gases[at];
                portion.Moles += added;
                cloud.Gases[at] = portion;
            }

            Store(cloud);
            return added;
        }

        /// <summary>Takes a gas back out of a tile's cloud, as much as there is of it. Nothing if there is no cloud.</summary>
        public void Take(Vector2Int tile, string gasId, float moles)
        {
            if (!_clouds.TryGetValue(tile, out Cloud cloud))
                return;

            int at = cloud.IndexOf(gasId);
            if (at < 0)
                return;

            MapEditorGasPortion portion = cloud.Gases[at];
            portion.Moles -= moles;
            portion.Released = Mathf.Min(portion.Released, portion.Moles);
            if (portion.Moles < LeastMoles)
                cloud.Gases.RemoveAt(at);
            else
                cloud.Gases[at] = portion;

            Store(cloud);
        }

        /// <summary>Puts a cloud over its tile, in place of any other. Gases with no moles are left out; past a full cloud, cut.</summary>
        public void Put(in MapEditorGasCloud put)
        {
            Cloud cloud = new() { Tile = TileOf(put.Position), FloorY = put.Position.y };
            float room = MapEditorSubstances.MostAmount;
            foreach (MapEditorGasPortion portion in put.Gases ?? Array.Empty<MapEditorGasPortion>())
            {
                float moles = Mathf.Min(portion.Moles, room);
                if (string.IsNullOrEmpty(portion.GasId) || !(moles >= LeastMoles) || cloud.IndexOf(portion.GasId) >= 0)
                    continue;

                room -= moles;
                cloud.Gases.Add(new MapEditorGasPortion
                {
                    GasId = portion.GasId, Moles = moles, Released = Mathf.Clamp(portion.Released, 0f, moles),
                });
            }

            _clouds.Remove(cloud.Tile);
            Store(cloud);
        }

        public bool Remove(Vector2Int tile, out MapEditorGasCloud removed)
        {
            bool isThere = _clouds.Remove(tile, out Cloud cloud);
            removed = isThere ? cloud.ToMap() : default;
            if (isThere)
                _changed.Add(tile);

            return isThere;
        }

        public void RemoveAll()
        {
            _changed.UnionWith(_clouds.Keys);
            _clouds.Clear();
        }

        /// <summary>Every cloud on the map, let go or not.</summary>
        public MapEditorGasCloud[] All()
        {
            MapEditorGasCloud[] all = new MapEditorGasCloud[_clouds.Count];
            int next = 0;
            foreach (Cloud cloud in _clouds.Values)
                all[next++] = cloud.ToMap();

            return all;
        }

        /// <summary>
        /// Every cloud that floats is let go: adds what goes, the floating moles of each gas, to <paramref name="into"/> and
        /// counts them released. False if none floats.
        /// </summary>
        public bool Release(List<MapEditorGasCloud> into)
        {
            into.Clear();
            _tiles.Clear();
            _tiles.AddRange(_clouds.Keys);
            foreach (Vector2Int tile in _tiles)
            {
                Cloud cloud = _clouds[tile];
                if (cloud.IsReleased)
                    continue;

                List<MapEditorGasPortion> going = new();
                for (int i = 0; i < cloud.Gases.Count; i++)
                {
                    MapEditorGasPortion portion = cloud.Gases[i];
                    float floating = portion.Moles - portion.Released;
                    if (floating >= LeastMoles)
                        going.Add(new MapEditorGasPortion { GasId = portion.GasId, Moles = floating });

                    portion.Released = portion.Moles;
                    cloud.Gases[i] = portion;
                }

                into.Add(new MapEditorGasCloud { Position = new Vector3(tile.x, cloud.FloorY, tile.y), Gases = going.ToArray() });
                _changed.Add(tile);
            }

            return into.Count > 0;
        }

        /// <summary>Fills <paramref name="into"/> with the tiles whose cloud changed since last asked, gone ones too.</summary>
        public bool TakeChanges(List<Vector2Int> into)
        {
            into.Clear();
            into.AddRange(_changed);
            _changed.Clear();
            return into.Count > 0;
        }

        /// <summary>Every tile with a cloud.</summary>
        public void Tiles(List<Vector2Int> into)
        {
            into.Clear();
            into.AddRange(_clouds.Keys);
        }

        private void Store(Cloud cloud)
        {
            _changed.Add(cloud.Tile);
            if (cloud.Total < LeastMoles)
            {
                _clouds.Remove(cloud.Tile);
                return;
            }

            _clouds[cloud.Tile] = cloud;
        }
    }
}
