using FishNet;
using SS3D.Core;
using SS3D.Logging;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.SpawnPoints;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// Server: keeps one creature alive for each creature marker on the map while a round runs (Scripts → Creatures in the
    /// map editor, npcs.md §7). A marker put down mid-round brings its creature at once; removing the marker removes it. A
    /// creature that dies or is cleared stays gone until the next round.
    /// </summary>
    internal sealed class NpcMapMarkers
    {
        private readonly NpcSubSystem _npcs;
        private readonly Dictionary<Vector2Int, Spawned> _spawned = new();
        private readonly Dictionary<Vector2Int, SpawnPointRecord> _wanted = new();
        private readonly List<Vector2Int> _gone = new();
        private SpawnPointRegistry _registry;
        private bool _dirty;

        /// <summary>A marker found the hostile cap full this round: said once, not every time the markers change.</summary>
        private bool _warnedFull;

        public NpcMapMarkers(NpcSubSystem npcs)
        {
            _npcs = npcs;
        }

        /// <summary>A round is running: the markers are live.</summary>
        public bool Active { get; private set; }

        public void StartRound()
        {
            if (!Active)
            {
                Active = true;
                _dirty = true;
                _warnedFull = false;
            }
        }

        /// <summary>The round is over; whoever calls this clears the creatures themselves.</summary>
        public void StopRound()
        {
            Active = false;
            _spawned.Clear();
        }

        public void Unbind()
        {
            StopRound();
            if (_registry != null)
            {
                _registry.Changed -= HandleChanged;
                _registry = null;
            }
        }

        /// <summary>Every tick. A map load changes markers many times over, so they are matched up once, here.</summary>
        public void Tick()
        {
            if (!Active)
            {
                return;
            }

            Bind();
            if (_dirty && _registry != null)
            {
                _dirty = false;
                MatchMarkers();
            }
        }

        private void Bind()
        {
            SpawnPointRegistry current = SubSystems.TryGet(out TileSubSystem tiles) ? tiles.SpawnPoints : null;
            if (current == _registry)
            {
                return;
            }

            if (_registry != null)
            {
                _registry.Changed -= HandleChanged;
            }

            _registry = current;
            _dirty = true;
            if (_registry != null)
            {
                _registry.Changed += HandleChanged;
            }
        }

        private void HandleChanged() => _dirty = true;

        private void MatchMarkers()
        {
            _wanted.Clear();
            foreach (SpawnPointRecord record in _registry.Records)
            {
                if (record.Kind == SpawnPointKind.Creature)
                {
                    _wanted[SpawnPointRegistry.TileKey(record.Position)] = record;
                }
            }

            _gone.Clear();
            foreach (KeyValuePair<Vector2Int, Spawned> pair in _spawned)
            {
                if (!_wanted.TryGetValue(pair.Key, out SpawnPointRecord record) || record.CreatureId != pair.Value.Id)
                {
                    _gone.Add(pair.Key);
                }
            }

            foreach (Vector2Int cell in _gone)
            {
                NpcActor npc = _spawned[cell].Npc;
                _spawned.Remove(cell);
                if (npc != null && npc.IsSpawned)
                {
                    InstanceFinder.ServerManager.Despawn(npc.NetworkObject);
                }
            }

            foreach (KeyValuePair<Vector2Int, SpawnPointRecord> pair in _wanted)
            {
                if (!_spawned.ContainsKey(pair.Key))
                {
                    Spawn(pair.Key, pair.Value);
                }
            }
        }

        private void Spawn(Vector2Int cell, SpawnPointRecord record)
        {
            if (NpcCatalog.Instance == null || !NpcCatalog.Instance.TryGet(record.CreatureId, out NpcActor prefab))
            {
                Log.Warning(_npcs, "Marker at {cell} wants an unknown creature {id}", Logs.ServerOnly, cell, record.CreatureId);
                return;
            }

            Vector3 position = new(record.Position.x, prefab.Profile.HoverHeight, record.Position.z);
            Quaternion facing = Quaternion.Euler(0f, TileHelper.GetRotationAngle(record.Direction), 0f);
            NpcActor npc = _npcs.ServerSpawn(prefab, position, facing);
            if (npc == null)
            {
                if (!_warnedFull)
                {
                    _warnedFull = true;
                    Log.Warning(_npcs, "No room for the creature at {cell}: {max} hostiles are alive already; further markers stay empty this round",
                        Logs.ServerOnly, cell, NpcSubSystem.MaxLiving);
                }

                return;
            }

            _spawned[cell] = new Spawned(record.CreatureId, npc);
        }

        private readonly struct Spawned
        {
            public readonly string Id;
            public readonly NpcActor Npc;

            public Spawned(string id, NpcActor npc)
            {
                Id = id;
                Npc = npc;
            }
        }
    }
}
