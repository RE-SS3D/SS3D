#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using Cysharp.Threading.Tasks;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Core.WorldReadiness;
using SS3D.Systems.Area;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using SS3D.Systems.WorldReadiness;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Unity.Profiling;
using UnityEngine;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// Handles a graph that contains all electricity circuits.
    /// </summary>
    /// <remarks>
    /// Graph topology is marked dirty on changes and rebuilt on the next tick.
    /// Cable placement uses <see cref="ITileMutationObserver"/> to refresh device edges.
    /// </remarks>
    public partial class ElectricitySubSystem : NetworkSubSystem, ITileMutationObserver, IWorldReady
    {
        private static readonly ProfilerMarker TickPerformanceMarker = new("SS3D.Electricity.Tick");
        private static readonly ProfilerMarker CircuitsTickPerformanceMarker = new("SS3D.Electricity.CircuitsTick");
        private static readonly ProfilerMarker AreaPowerPerformanceMarker = new("SS3D.Electricity.AreaPower");
        private static readonly ProfilerMarker LightsPerformanceMarker = new("SS3D.Electricity.Lights");
        private static readonly ProfilerMarker OnTickPerformanceMarker = new("SS3D.Electricity.OnTick");

        private readonly ReadyListeners _awaitingReady = new();

        public event Action WhenReady { add => _awaitingReady.Add(value); remove => _awaitingReady.Remove(value); }

        /// <summary>
        /// Called each time the electricity system updates, on the server and on every client (each runs the
        /// electricity channel of <see cref="SimulationClock"/>). Subscribers should use this instead of Unity update loops.
        /// </summary>
        public event Action OnTick;

        /// <summary>Seconds of power one tick accounts for.</summary>
        public float TickSeconds => _tickRate;

        public bool IsReady { get; private set; }

        private bool _graphIsDirty;
        private bool _apcConsumerIndexDirty = true;
        private List<Circuit> _circuits = new();
        private readonly Dictionary<IElectricDevice, Circuit> _circuitByDevice = new();
        private readonly LightFixtureTicker _lightFixtures = new();
        private readonly List<IPowerConsumer> _registeredConsumers = new();
        private readonly List<IElectricDevice> _registeredDevices = new();
        private readonly HashSet<IElectricDevice> _registeredSet = new();
        private readonly PowerLoads _loads = new();
        private Func<IPowerConsumer, bool> _cableFed;
        private readonly Dictionary<IApcChannelSource, float> _lastApcGridInputKw = new();
        private readonly Dictionary<IApcChannelSource, float> _lastApcGridAvailableKw = new();
        private readonly List<PlacedTileObject> _liveDeviceTiles = new();
        private ElectricGraph _electricityGraph;
        private CancellationTokenSource _readinessCts;

        [SerializeField]
        private float _tickRate = 0.2f;
        private SimulationChannel _channel;

        /// <summary>This process's electricity channel, kept after the subsystem stops (the map editor's pause lifts it then too).</summary>
        public static SimulationChannel Channel { get; private set; }

        public override void OnStartNetwork()
        {
            base.OnStartNetwork();
            // World suspension (map load, clear, import) pauses this channel, so ticks never walk devices whose
            // despawn is still draining; the graph is rebuilt on the first tick after the last scope closes.
            _channel = Channel = SimulationClock.GetOrCreate("electricity", _tickRate, pausedByWorldSuspension: true);
            _channel.Resumed -= HandleChannelResumed;
            _channel.Resumed += HandleChannelResumed;
            _channel.Subscribe(HandleChannelTick);
        }

        /// <summary>
        /// A client's channel stops with the session. The ObserversRpc this replaced stopped on disconnect; a channel that
        /// kept firing would tick devices whose objects are being destroyed (mppm:reconnect).
        /// </summary>
        public override void OnStopNetwork()
        {
            UnsubscribeFromChannel();
            base.OnStopNetwork();
        }

        private void UnsubscribeFromChannel()
        {
            if (_channel == null) return;
            _channel.Unsubscribe(HandleChannelTick);
            _channel.Resumed -= HandleChannelResumed;
            _channel = null;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _electricityGraph = new();
            _circuits = new();
            SubSystems.Get<TileSubSystem>().Maps.AddObserver(this);
            AwaitAreasThenMarkReady().Forget();
            EnsureSystemsViewRegistered();
        }

        protected override void OnDestroyed()
        {
            UnsubscribeFromChannel();
            UnregisterSystemsView();

            _readinessCts?.Cancel();
            _readinessCts?.Dispose();
            _readinessCts = null;

            if (SubSystems.TryGet(out WorldReadinessSubSystem readiness))
            {
                readiness.PhaseChanged -= HandleReadinessPhaseChanged;
            }

            SubSystems.GetOrNull<TileSubSystem>()?.Maps.RemoveObserver(this);
            base.OnDestroyed();
        }

        private async UniTaskVoid AwaitAreasThenMarkReady()
        {
            _readinessCts?.Cancel();
            _readinessCts?.Dispose();
            _readinessCts = new CancellationTokenSource();
            CancellationToken ct = _readinessCts.Token;

            if (!SubSystems.TryGet(out WorldReadinessSubSystem readiness))
            {
                MarkReady();
                return;
            }

            readiness.PhaseChanged -= HandleReadinessPhaseChanged;
            readiness.PhaseChanged += HandleReadinessPhaseChanged;

            try
            {
                await readiness.WaitUntilAsync(WorldReadyPhase.AreasFlooded, ct);
                if (!ct.IsCancellationRequested)
                {
                    MarkReady();
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        private void HandleReadinessPhaseChanged(WorldReadyPhase phase)
        {
            if (phase != WorldReadyPhase.None || !IsServerInitialized)
            {
                return;
            }

            // Station restore reset — clear ready and wait for AreasFlooded again.
            IsReady = false;
            AwaitAreasThenMarkReady().Forget();
        }

        private void MarkReady()
        {
            if (IsReady)
            {
                return;
            }

            IsReady = true;
            _awaitingReady.CallAndLetGo();

            if (SubSystems.TryGet(out WorldReadinessSubSystem readiness))
            {
                readiness.NotifyElectricityReady();
            }
        }

        public bool TryGetCircuitStats(IElectricDevice device, IPowerStorage apcCell, out CircuitStats stats)
        {
            if (this.RefuseOnClient())
            {
                stats = default;
                return false;
            }

            stats = default;
            Circuit circuit = TryGetCircuitForDevice(device);
            if (circuit == null)
            {
                return false;
            }

            stats = circuit.GetStats(apcCell);
            return true;
        }

        public bool TryGetApcCircuitStats(IApcChannelSource apc, IPowerStorage apcCell, out CircuitStats stats)
        {
            if (this.RefuseOnClient())
            {
                stats = default;
                return false;
            }

            stats = default;
            if (apc == null)
            {
                return false;
            }

            EnsureApcConsumerIndex();
            stats = AreaApcPowerDistribution.BuildApcStats(GetApcGridInputKw(apc), apcCell, _loads.OfApc(apc), apc.Channels);
            if (_lastApcGridAvailableKw.TryGetValue(apc, out float gridAvailableKw))
            {
                stats.GridAvailableKw = gridAvailableKw;
            }
            else if (apc is IElectricDevice apcDevice)
            {
                stats.GridAvailableKw = GetAvailableGridSupplyForApc(apcDevice);
            }

            return true;
        }

        /// <summary>
        /// Server: what the grid that feeds the most rooms stores in its SMES units and generates; false while none feeds any.
        /// That is the station's: a shuttle's or an outpost's is smaller.
        /// </summary>
        public bool TryReadMainGrid(out float storedKwh, out float capacityKwh, out float generatedKw)
        {
            storedKwh = capacityKwh = generatedKw = 0f;
            Circuit main = null;
            foreach (Circuit circuit in _circuits)
                if (circuit.ApcChannelSources.Count > (main?.ApcChannelSources.Count ?? 0)) main = circuit;
            if (!IsServerInitialized || main == null) return false;
            main.ReadStorage(_tickRate, out storedKwh, out capacityKwh, out _);
            generatedKw = main.GetProducerSupplyKw();
            return true;
        }

        /// <summary>
        /// Drop all registered devices/circuits. Call after <see cref="TileMap.Clear"/> when despawn
        /// may lag behind the emptied chunk dictionary.
        /// </summary>
        public void ClearRegisteredDevices()
        {
            _registeredDevices.Clear();
            _registeredSet.Clear();
            _registeredConsumers.Clear();
            _lastApcGridInputKw.Clear();
            _lastApcGridAvailableKw.Clear();
            _loads.Clear();
            _circuits.Clear();
            _circuitByDevice.Clear();
            _electricityGraph?.Clear();
            _graphIsDirty = true;
            _apcConsumerIndexDirty = true;
            BumpSystemsViewTopology();
        }

        /// <summary>
        /// Marks the APC→consumer index dirty after area membership changes.
        /// Call from Area APC register/unregister/rebuild paths.
        /// </summary>
        public void InvalidateAreaConsumerIndex()
        {
            _apcConsumerIndexDirty = true;
            BumpSystemsViewTopology();
        }

        // A template load ends in a resumption: the graph rebuilds on the next tick, and the Power view's structure is
        // rebuilt now too, or it would keep the map from before the load (electricity map, Extension points: Systems view).
        private void HandleChannelResumed()
        {
            _graphIsDirty = true;
            BumpSystemsViewTopology();
        }

        private void HandleChannelTick()
        {
            // Between the transport dropping and OnStopNetwork, a client's objects are already going away.
            if (!IsServerInitialized && (ClientManager == null || !ClientManager.Started)) return;
            using (TickPerformanceMarker.Auto())
            {
                // Tile changes spread over frames (a big blast's wreckage): hold power still, rebuild once.
                if (IsServerInitialized && _circuits != null && !(_graphIsDirty && TileMutationBatch.IsOpen))
                {
                    HandleCircuitsUpdate();
                    EnsureSystemsViewRegistered();
                }

                using (OnTickPerformanceMarker.Auto())
                {
                    OnTick?.Invoke();
                }

                // After the areas worked out their lighting on OnTick.
                if (IsServerInitialized)
                {
                    using ProfilerMarker.AutoScope lights = LightsPerformanceMarker.Auto();
                    _lightFixtures.Tick();
                }
            }
        }

        public void HandleCircuitsUpdate()
        {
            if (this.RefuseOnClient()) return;
            using (CircuitsTickPerformanceMarker.Auto())
            {
                if (_graphIsDirty)
                {
                    RebuildElectricGraph();
                    UpdateAllCircuitsTopology();
                    _graphIsDirty = false;
                }

                EnsureApcConsumerIndex();
                foreach (Circuit circuit in _circuits)
                {
                    circuit.UpdateCableDistributionOnly(_tickRate);
                }

                UpdateAreaScopedPower();

                foreach (Circuit circuit in _circuits)
                {
                    circuit.ChargePendingProducerSurplus(_tickRate);
                }
            }
        }

        private void UpdateAreaScopedPower()
        {
            using (AreaPowerPerformanceMarker.Auto())
            {
                if (!SubSystems.TryGet(out AreaSubSystem areaSubSystem))
                    return;

                _loads.TickUnmetered(_tickRate);

                // Indexed: foreach over the IReadOnlyList boxes its enumerator every tick.
                IReadOnlyList<AreaRecord> areas = areaSubSystem.GetAllAreas();
                for (int i = 0; i < areas.Count; i++)
                {
                    AreaRecord record = areas[i];
                    if (record.Apc is not IApcChannelSource apc
                        || record.Apc is not IPowerStorage apcStorage
                        || record.Apc is not IElectricDevice apcDevice
                        || !TryGetLiveTileObject(apcDevice, out _))
                    {
                        continue;
                    }

                    Circuit circuit = TryGetCircuitForDevice(apcDevice);
                    float gridAvailableKw = circuit?.GetAvailableGridSupplyForArea(_tickRate) ?? 0f;
                    if (apc is IApcLoadShedder shedder)
                    {
                        shedder.ServerShedForCellCharge();
                    }

                    PowerLoad load = _loads.OfApc(apc);
                    ApcControlFlags channels = apc.Channels;
                    float gridDrawKw = Math.Min(load.DemandKw(channels), gridAvailableKw);
                    _lastApcGridAvailableKw[apc] = gridAvailableKw;
                    _lastApcGridInputKw[apc] = gridDrawKw;
                    circuit?.DrawGridPowerForArea(gridDrawKw, _tickRate);
                    AreaApcPowerDistribution.PowerRoom(apcStorage, gridDrawKw, load, channels, _tickRate);
                }

                ApcCellRefill.Run(this, areas, _tickRate);
            }
        }

        private void EnsureApcConsumerIndex()
        {
            if (this.RefuseOnClient()) return;
            if (!_apcConsumerIndexDirty)
            {
                return;
            }

            RebuildApcConsumerIndex();
            _apcConsumerIndexDirty = false;
        }

        private void RebuildApcConsumerIndex()
        {
            if (this.RefuseOnClient()) return;
            if (!SubSystems.TryGet(out AreaSubSystem areaSubSystem))
            {
                _loads.Clear();
            }
            else
            {
                _loads.Rebuild(_registeredConsumers, areaSubSystem);
            }

            foreach (Circuit circuit in _circuits)
            {
                circuit.ResortConsumers();
            }
        }

        /// <summary>
        /// True when the consumer draws from an area APC (not cable-only). Uses the rebuilt index.
        /// </summary>
        internal bool IsIndexedAreaScopedConsumer(IPowerConsumer consumer)
        {
            EnsureApcConsumerIndex();
            return consumer != null && _loads.IsRoomFed(consumer);
        }

        internal bool TryGetIndexedApcForConsumer(IPowerConsumer consumer, out IApcChannelSource apc)
        {
            EnsureApcConsumerIndex();
            if (consumer != null && _loads.TryGetApc(consumer, out apc))
            {
                return true;
            }

            apc = null;
            return false;
        }

        /// <summary>
        /// Server: this consumer's <see cref="IPowerConsumer.PowerNeeded"/> changed. The tick works from sums, so a draw
        /// that changes without this call is never seen.
        /// </summary>
        public void NotifyDrawChanged(IPowerConsumer consumer) => _loads.DrawChanged(consumer);

        private float GetApcGridInputKw(IApcChannelSource apc)
        {
            if (this.RefuseOnClient()) return 0f;
            if (_lastApcGridInputKw.TryGetValue(apc, out float lastGridInputKw))
            {
                return lastGridInputKw;
            }

            return apc is IElectricDevice apcDevice ? GetAvailableGridSupplyForApc(apcDevice) : 0f;
        }

        private float GetAvailableGridSupplyForApc(IElectricDevice apcDevice)
        {
            if (this.RefuseOnClient()) return 0f;
            return TryGetCircuitForDevice(apcDevice)?.GetAvailableGridSupplyForArea(_tickRate) ?? 0f;
        }

        /// <summary>
        /// Server: <paramref name="device"/> is cabled into a circuit that takes power (/tg/'s <c>powernet</c> check,
        /// e.g. a tesla coil keeps arc energy only on one).
        /// </summary>
        public bool IsOnGrid(IElectricDevice device)
        {
            if (this.RefuseOnClient()) return false;
            return TryGetCircuitForDevice(device)?.HasLoadOrStorage ?? false;
        }

        internal Circuit TryGetCircuitForDevice(IElectricDevice device)
        {
            if (this.RefuseOnClient()) return null;
            if (device == null || !_circuitByDevice.TryGetValue(device, out Circuit circuit))
            {
                return null;
            }

            return circuit;
        }

        public void AddElectricalElement(IElectricDevice device)
        {
            if (this.RefuseOnClient()) return;
            if (_electricityGraph == null || !TryGetLiveTileObject(device, out _))
            {
                return;
            }

            if (_registeredSet.Add(device))
            {
                _registeredDevices.Add(device);
                if (device is IPowerConsumer consumer)
                    _registeredConsumers.Add(consumer);
            }

            _graphIsDirty = true;
            _apcConsumerIndexDirty = true;
            PowerStateVersion.Bump();
        }

        // No RefuseOnClient: OnStopServer and scene teardown call this after the server side is gone.
        public void RemoveElectricalElement(IElectricDevice device)
        {
            // Must unregister even when TileObject is already null — BasicElectricDevice.OnDestroyed
            // runs after Unity considers the GO destroyed, so TileObject returns null. Requiring a
            // live tile left zombies in _registeredDevices → NRE on RebuildElectricGraph (map Clear /
            // DMM import). Hit 2026-07-28.
            if (_electricityGraph == null || device == null)
            {
                return;
            }

            if (_registeredSet.Remove(device))
            {
                _registeredDevices.Remove(device);
                if (device is IPowerConsumer consumer)
                    _registeredConsumers.Remove(consumer);
            }

            if (device is IApcChannelSource apc)
            {
                _lastApcGridInputKw.Remove(apc);
                _lastApcGridAvailableKw.Remove(apc);
                _loads.Forget(apc);
            }

            _graphIsDirty = true;
            _apcConsumerIndexDirty = true;
            PowerStateVersion.Bump();
        }

        /// <summary>
        /// Takes a live machine off the grid and switches it off: no tick reaches it any more to do that. A despawning one
        /// needs only <see cref="RemoveElectricalElement"/>; its power handlers must not run.
        /// </summary>
        public void DisconnectElectricalElement(IElectricDevice device)
        {
            if (this.RefuseOnClient()) return;
            RemoveElectricalElement(device);
            if (device is IPowerConsumer consumer)
            {
                consumer.PowerStatus = PowerStatus.Inactive;
            }
        }

        private void RebuildElectricGraph()
        {
            for (int i = _registeredDevices.Count - 1; i >= 0; i--)
            {
                IElectricDevice device = _registeredDevices[i];
                if (!TryGetLiveTileObject(device, out PlacedTileObject tileObject)
                    || IsOrphanedAfterMapClear(tileObject))
                {
                    _registeredDevices.RemoveAt(i);
                    _registeredSet.Remove(device);
                    if (device is IPowerConsumer consumer)
                        _registeredConsumers.Remove(consumer);
                    continue;
                }

                _liveDeviceTiles.Add(tileObject);
            }

            _electricityGraph.Rebuild(_liveDeviceTiles);
            _liveDeviceTiles.Clear();
        }

        /// <summary>
        /// Interface-typed <see cref="IElectricDevice"/> skips Unity fake-null on <c>?.</c>.
        /// Accessing <see cref="IElectricDevice.TileObject"/> on a destroyed <see cref="ApcController"/>
        /// throws MissingReferenceException — check UnityEngine.Object first.
        /// </summary>
        internal static bool TryGetLiveTileObject(IElectricDevice device, out PlacedTileObject tileObject)
        {
            tileObject = null;
            if (device == null)
                return false;

            if (device is UnityEngine.Object unityObject && !unityObject)
                return false;

            tileObject = device.TileObject;
            return tileObject != null;
        }

        /// <summary>
        /// TileMap.Clear empties the chunk dictionary before FishNet finishes despawning devices.
        /// Those zombies still report a non-null TileObject but have no chunk — prune them.
        /// </summary>
        private static bool IsOrphanedAfterMapClear(PlacedTileObject tileObject)
        {
            if (tileObject == null)
                return true;

            TileMap map = TileMaps.MapOf(tileObject);
            if (map == null)
                return true;

            Vector3 world = new(tileObject.WorldOrigin.x, 0f, tileObject.WorldOrigin.y);
            return map.GetChunk(world) == null;
        }

        public void OnTilePlaced(ITileOccupant occupant, TileCoord coord)
        {
            if (this.RefuseOnClient()) return;
            if (occupant is not PlacedTileObject placed)
                return;

            if (placed.Connector is CablesAdjacencyConnector)
            {
                RefreshNeighbouringElectricDevices(placed);
                BumpSystemsViewTopology();
            }
        }

        public void OnTileCleared(ITileOccupant occupant, TileCoord coord, TileLayer layer)
        {
            if (this.RefuseOnClient()) return;
            if (occupant is not PlacedTileObject placed)
                return;

            if (placed.Connector is CablesAdjacencyConnector)
            {
                RefreshNeighbouringElectricDevices(placed);
                BumpSystemsViewTopology();
            }
        }

        public void OnChunkCreated(TileChunkRef chunk)
        {
        }

        public void OnTileStateChanged(TileCoord coord)
        {
        }

        private void RefreshNeighbouringElectricDevices(PlacedTileObject topologyTile)
        {
            if (this.RefuseOnClient()) return;
            foreach (PlacedTileObject neighbour in ElectricNeighbourLookup.GetNeighbours(topologyTile))
            {
                if (neighbour.TryGetComponent(out IElectricDevice device))
                    RefreshElectricalElement(device);
            }
        }

        private void RefreshElectricalElement(IElectricDevice device)
        {
            if (this.RefuseOnClient()) return;
            RemoveElectricalElement(device);
            AddElectricalElement(device);
        }

        private void UpdateAllCircuitsTopology()
        {
            _circuits.Clear();
            _circuitByDevice.Clear();

            foreach (List<IElectricDevice> devices in _electricityGraph.JoinedDevices())
            {
                Circuit circuit = new Circuit();
                foreach (IElectricDevice device in devices)
                {
                    circuit.AddElectricDevice(device);
                    _circuitByDevice[device] = circuit;
                }

                circuit.SetCableDistributionFilter(_cableFed ??= consumer => !IsIndexedAreaScopedConsumer(consumer), _loads);
                _circuits.Add(circuit);
            }

            BumpSystemsViewTopology();
        }
    }
}
