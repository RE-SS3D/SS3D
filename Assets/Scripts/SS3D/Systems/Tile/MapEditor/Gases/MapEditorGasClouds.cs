using System;
using System.Collections.Generic;
using FishNet;
using FishNet.Connection;
using FishNet.Managing.Client;
using FishNet.Managing.Server;
using FishNet.Transporting;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Gases
{
    /// <summary>
    /// The station's <see cref="IMapEditorGases"/>, on every peer while the map editor exists (<see cref="MapEditorSubstances.Bind"/>).
    /// The server keeps the clouds (<see cref="MapEditorGasCloudStore"/>) and lets them into atmos through the matter ledger, as
    /// an admin tool's gas (Decision 72); every client is told of them by broadcast, and asks for all of them once its editor
    /// exists. Clouds are let go when the editor's pause lifts, on a step, or when someone closes the editor in a round that
    /// isn't paused; those of a map that loads with nobody editing go as soon as the station's air runs, unseen.
    /// </summary>
    public sealed class MapEditorGasClouds : IMapEditorGases, IDisposable
    {
        // Seconds a client waits between answered requests for every cloud.
        private const float RequestSeconds = 2f;

        private readonly MapEditorGasCloudStore _store = new();
        private readonly List<MapEditorGasCloud> _releasing = new();
        private readonly List<Vector2Int> _tiles = new();
        private readonly Dictionary<int, float> _answeredAt = new();
        private readonly ServerManager _server;
        private readonly ClientManager _client;

        private bool _paused;
        private bool _hasLoaded;
        private ReagentRegistry _offeredFrom;
        private MapEditorGas[] _offered = Array.Empty<MapEditorGas>();

        public MapEditorGasClouds()
        {
            _server = InstanceFinder.ServerManager;
            _client = InstanceFinder.ClientManager;
            AtmosSubSystem.Channel.Subscribe(OnAirTick);
            _server?.RegisterBroadcast<MapEditorGasCloudsRequest>(OnRequest);
            if (_client == null)
                return;

            _client.RegisterBroadcast<MapEditorGasCloudsMessage>(MapEditorGasCloudView.Receive);
            if (_client.Started)
                _client.Broadcast(new MapEditorGasCloudsRequest());
        }

        public void Dispose()
        {
            AtmosSubSystem.Channel.Unsubscribe(OnAirTick);
            _server?.UnregisterBroadcast<MapEditorGasCloudsRequest>(OnRequest);
            _client?.UnregisterBroadcast<MapEditorGasCloudsMessage>(MapEditorGasCloudView.Receive);
            MapEditorGasCloudView.Clear();
        }

        private static bool IsServer => InstanceFinder.IsServerStarted;

        public IReadOnlyList<MapEditorGas> Kinds
        {
            get
            {
                ReagentRegistry registry = Registry();
                if (registry != null && _offeredFrom != registry)
                {
                    _offeredFrom = registry;
                    _offered = Offer(registry);
                }

                return _offered;
            }
        }

        /// <summary>Whether the map editor's pause holds the clouds. Letting it go lets them into the air.</summary>
        public bool SimulationPaused
        {
            get => _paused;
            set
            {
                bool isResumed = _paused && !value;
                _paused = value;
                if (isResumed)
                    Release();
            }
        }

        /// <summary>Server: the step lets every floating cloud into the air; atmos steps on its own.</summary>
        public void StepOnce() => Release();

        public bool TryGetCloud(Vector3 point, out string gasId, out float moles)
        {
            bool isThere = MapEditorGasCloudView.TryGetAt(MapEditorGasCloudStore.TileOf(point), out ushort reagent, out moles);
            gasId = isThere ? Registry()?.IdOf(reagent) : null;
            return gasId != null;
        }

        public string DescribeTile(Vector3 point) => MapEditorGasCloudView.Describe(MapEditorGasCloudStore.TileOf(point));

        [ReagentIdBoundary("the map editor names gases by id, as its map files do")]
        public float ServerAddToCloud(Vector3 point, string gasId, float moles)
        {
            if (!IsServer || !IsGas(gasId) || !HasFloor(point))
                return 0f;

            float added = _store.Add(MapEditorGasCloudStore.TileOf(point), point.y, gasId, moles);
            Send();
            return added;
        }

        public void ServerTakeFromCloud(Vector3 point, string gasId, float moles)
        {
            if (!IsServer)
                return;

            _store.Take(MapEditorGasCloudStore.TileOf(point), gasId, moles);
            Send();
        }

        public bool ServerRemoveCloud(Vector3 point, out MapEditorGasCloud cloud)
        {
            cloud = default;
            if (!IsServer || !_store.Remove(MapEditorGasCloudStore.TileOf(point), out cloud))
                return false;

            Send();
            return true;
        }

        public void ServerPutCloud(in MapEditorGasCloud cloud)
        {
            if (!IsServer)
                return;

            _store.Put(cloud);
            Send();
        }

        public IReadOnlyList<MapEditorGasCloud> ServerClouds() => _store.All();

        // A map file can hold anything: gases this build lacks are left out and counted.
        [ReagentIdBoundary("the map editor names gases by id, as its map files do")]
        public IReadOnlyList<string> ServerLoadClouds(IReadOnlyList<MapEditorGasCloud> clouds)
        {
            List<string> unknown = new();
            if (!IsServer)
                return unknown;

            _store.RemoveAll();
            foreach (MapEditorGasCloud cloud in clouds)
            {
                List<MapEditorGasPortion> known = new();
                foreach (MapEditorGasPortion portion in cloud.Gases ?? Array.Empty<MapEditorGasPortion>())
                {
                    if (IsGas(portion.GasId))
                        known.Add(new MapEditorGasPortion { GasId = portion.GasId, Moles = portion.Moles });
                    else
                        unknown.Add(portion.GasId);
                }

                _store.Put(new MapEditorGasCloud { Position = cloud.Position, Gases = known.ToArray() });
            }

            _hasLoaded = MapEditorGases.IsAnyoneEditing?.Invoke() != true;
            Send();
            return unknown;
        }

        public void ServerMapCleared()
        {
            if (!IsServer)
                return;

            _store.RemoveAll();
            _hasLoaded = false;
            Send();
        }

        public void ServerEditorClosed()
        {
            if (!_paused)
                Release();
        }

        private void Release()
        {
            if (!IsServer || _hasLoaded || !TryGetAir(out AtmosSubSystem atmos, out TileSubSystem tiles))
                return;

            Send();
            if (_store.Release(_releasing))
                LetGo(atmos, tiles);

            Send();
        }

        // The first air tick after a map loaded: its rooms have their starting air, and the clouds go into it.
        private void OnAirTick()
        {
            if (!_hasLoaded || !IsServer || !TryGetAir(out AtmosSubSystem atmos, out TileSubSystem tiles))
                return;

            _hasLoaded = false;
            if (_store.Release(_releasing))
                LetGo(atmos, tiles);

            Send();
        }

        [ReagentIdBoundary("the map editor names gases by id, as its map files do")]
        private void LetGo(AtmosSubSystem atmos, TileSubSystem tiles)
        {
            ReagentRegistry registry = Registry();
            foreach (MapEditorGasCloud cloud in _releasing)
            {
                TileCoord coord = tiles.QueryService.WorldToTile(cloud.Position);
                foreach (MapEditorGasPortion portion in cloud.Gases)
                {
                    int slot = registry?.GasIndexOf(portion.GasId) ?? -1;
                    if (slot >= 0)
                        atmos.LedgerSite.GiveGasNow(coord, new GasId((ushort)slot), portion.Moles, AtmosConstants.StandardTemperature,
                            MatterAccount.Admin);
                }
            }

            _releasing.Clear();
        }

        // Loaded clouds are sent once they have been let go: nobody is to see them float.
        private void Send()
        {
            if (!IsServer || _hasLoaded || !_store.TakeChanges(_tiles))
                return;

            _server.Broadcast(new MapEditorGasCloudsMessage { Clouds = Snapshots(_tiles) });
        }

        private void OnRequest(NetworkConnection connection, MapEditorGasCloudsRequest request, Channel channel)
        {
            float now = Time.unscaledTime;
            if (_hasLoaded || (_answeredAt.TryGetValue(connection.ClientId, out float at) && now < at + RequestSeconds))
                return;

            _answeredAt[connection.ClientId] = now;
            _store.Tiles(_tiles);
            _server.Broadcast(connection, new MapEditorGasCloudsMessage { Clouds = Snapshots(_tiles), IsAll = true });
        }

        [ReagentIdBoundary("the map editor names gases by id, as its map files do")]
        private MapEditorGasCloudSnapshot[] Snapshots(List<Vector2Int> tiles)
        {
            ReagentRegistry registry = Registry();
            MapEditorGasCloudSnapshot[] snapshots = new MapEditorGasCloudSnapshot[tiles.Count];
            for (int i = 0; i < tiles.Count; i++)
            {
                snapshots[i] = new MapEditorGasCloudSnapshot { Tile = tiles[i] };
                if (registry == null || !_store.TryGet(tiles[i], out MapEditorGasCloud cloud, out bool isReleased))
                    continue;

                snapshots[i].FloorY = cloud.Position.y;
                snapshots[i].IsReleased = isReleased;
                snapshots[i].Reagents = new ushort[cloud.Gases.Length];
                snapshots[i].Moles = new float[cloud.Gases.Length];
                for (int gas = 0; gas < cloud.Gases.Length; gas++)
                {
                    snapshots[i].Reagents[gas] = registry.IndexOf(cloud.Gases[gas].GasId);
                    snapshots[i].Moles[gas] = cloud.Gases[gas].Moles;
                }
            }

            return snapshots;
        }

        [ReagentIdBoundary("the map editor names gases by id, as its map files do")]
        private static bool IsGas(string gasId) => !string.IsNullOrEmpty(gasId) && Registry()?.GasIndexOf(gasId) >= 0;

        private static bool HasFloor(Vector3 point) =>
            SubSystems.TryGet(out TileSubSystem tiles) && tiles.CurrentMap != null
            && tiles.CurrentMap.TryGetTileLocation(TileLayer.Plenum, point, out ITileLocation plenum) && !plenum.IsFullyEmpty();

        // The station's air is up: its cells exist and take gas through the ledger.
        private static bool TryGetAir(out AtmosSubSystem atmos, out TileSubSystem tiles)
        {
            tiles = null;
            return SubSystems.TryGet(out atmos) && atmos.IsReady && atmos.LedgerSite != null
                && SubSystems.TryGet(out tiles) && tiles.QueryService != null;
        }

        private static MapEditorGas[] Offer(ReagentRegistry registry)
        {
            MapEditorGas[] offered = new MapEditorGas[registry.Gases.Count];
            for (int slot = 0; slot < offered.Length; slot++)
            {
                ReagentDefinition gas = registry.Gases[slot];
                Color color = gas.Color;
                color.a = 1f;
                offered[slot] = new MapEditorGas(gas.Id, gas.DisplayName, color);
            }

            return offered;
        }

        private static ReagentRegistry Registry() => SubSystems.TryGet(out SubstancesSubSystem substances) ? substances.Registry : null;
    }
}
