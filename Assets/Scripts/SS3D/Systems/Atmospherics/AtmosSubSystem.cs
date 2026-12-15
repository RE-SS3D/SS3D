using Cysharp.Threading.Tasks;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Core.WorldReadiness;
using SS3D.Logging;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Atmospherics.Visualization;
using SS3D.Systems.Area;
using SS3D.Systems.Tile;
using SS3D.Systems.WorldReadiness;
using System;
using System.Collections.Generic;
using System.Threading;
using Unity.Profiling;
using UnityEngine;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// Server-authoritative atmospherics coordinator. Owns the Burst-job simulation and tick loop.
    /// </summary>
    public sealed partial class AtmosSubSystem : NetworkSubSystem, IWorldReady
    {
        private static readonly ProfilerMarker SimPerformanceMarker = new("SS3D.Atmos.Sim");
        private static readonly ProfilerMarker UploadPerformanceMarker = new("SS3D.Atmos.Upload");
        private static readonly ProfilerMarker NetworkSyncPerformanceMarker = new("SS3D.Atmos.NetworkSync");

        // Keeps a client under 300 KB/s of patches with room for transport overhead, however much of
        // the station changes at once. Chunks over the cap wait their turn, oldest first.
        private const int MaxPatchesPerTick = 16;

        [SerializeField] private GasRegistry _gasRegistry;

        private AtmosSimulation _simulation;
        private AtmosTileObserver _tileObserver;
        private AtmosPipeObserver _pipeObserver;
        private AtmosPipeSimulation _pipeSimulation;
        private GasPipeNetworkRegistry _pipeRegistry;
        private AtmosGasMarkers _gasMarkers;
        private readonly AtmosPortRegistry _portRegistry = new();
        private readonly AtmosAreaPortIndex _areaPortIndex = new();
        private AtmosVisualizationBridge _visualizationBridge;
        private AtmosClientVisualizationBridge _clientVisualizationBridge;
        private AtmosDirtyChunkTracker _dirtyChunkTracker;
        private AtmosChunkPatchBuilder _patchBuilder;
        private readonly List<Vector2Int> _dirtyChunkBuffer = new();
        private CancellationTokenSource _readinessCts;

        public event Action WhenReady;

        public bool IsReady { get; private set; }

        public GasRegistry GasRegistry => _gasRegistry;
        public float TickInterval => AtmosConstants.TickInterval;
        public AtmosSimulation Simulation => _simulation;
        public AtmosPipeSimulation PipeSimulation => _pipeSimulation;
        public GasPipeNetworkRegistry PipeRegistry => _pipeRegistry;
        public AtmosPortRegistry PortRegistry => _portRegistry;

        /// <summary>
        /// Area → vent/scrubber index. Rebuilds on invalidate (port register or area reflood).
        /// </summary>
        public AtmosAreaPortIndex AreaPortIndex => _areaPortIndex;

        /// <summary>
        /// The atmos channel of <see cref="SimulationClock"/>: the simulation and anything that samples it per tick
        /// (air alarms). World suspension pauses it.
        /// </summary>
        public static SimulationChannel Channel => SimulationClock.GetOrCreate("atmos", AtmosConstants.TickInterval, pausedByWorldSuspension: true);

        /// <summary>The debug pause: holds the atmos channel, so no ticks build up while it's set.</summary>
        public bool SimulationPaused
        {
            get => Channel.Paused;
            set => Channel.Paused = value;
        }

        public float LastTickMilliseconds { get; private set; }

        /// <summary>Cost of <see cref="AtmosSimulation.Tick"/> alone in the last tick.</summary>
        public float LastSimulationMilliseconds { get; private set; }

        /// <summary>Chunk patches the last tick sent to clients.</summary>
        public int LastPatchChunks { get; private set; }

        /// <summary>Atmos ticks run on this server so far.</summary>
        public int TickCount { get; private set; }

        public override void OnStartServer()
        {
            base.OnStartServer();

            if (!TryGetComponent<AtmosDebugController>(out _))
                gameObject.AddComponent<AtmosDebugController>();

            if (!TryGetComponent<AtmosVisualizationBridge>(out _))
                _visualizationBridge = gameObject.AddComponent<AtmosVisualizationBridge>();
            else
                _visualizationBridge = GetComponent<AtmosVisualizationBridge>();

            _dirtyChunkTracker = new AtmosDirtyChunkTracker();
            _patchBuilder = new AtmosChunkPatchBuilder();

            if (SubSystems.TryGet(out WorldReadinessSubSystem readiness))
            {
                readiness.PhaseChanged += HandleReadinessPhaseChanged;
            }

            Channel.Subscribe(HandleChannelTick);
            ListenForIgnition();
            EnsureSystemsViewRegistered();
            InitializeWhenMapReady().Forget();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();

            if (!TryGetComponent<AtmosWindView>(out _))
                gameObject.AddComponent<AtmosWindView>();
            StartScorchClient();

            // Hosts already get visuals through the server-side AtmosVisualizationBridge above;
            // only pure clients need to build their own atlas from networked chunk patches.
            if (IsServerInitialized)
                return;

            if (!TryGetComponent<AtmosClientVisualizationBridge>(out _))
                _clientVisualizationBridge = gameObject.AddComponent<AtmosClientVisualizationBridge>();
            else
                _clientVisualizationBridge = GetComponent<AtmosClientVisualizationBridge>();
        }

        private void HandleReadinessPhaseChanged(WorldReadyPhase phase)
        {
            if (phase != WorldReadyPhase.None || !IsServerInitialized)
            {
                return;
            }

            DisposeSimulation();
            _dirtyChunkTracker = new AtmosDirtyChunkTracker();
            _dirtyChunkBuffer.Clear();
            InitializeWhenMapReady().Forget();
        }

        private async UniTaskVoid InitializeWhenMapReady()
        {
            _readinessCts?.Cancel();
            _readinessCts?.Dispose();
            _readinessCts = new CancellationTokenSource();
            CancellationToken ct = _readinessCts.Token;

            WorldReadinessSubSystem readiness = null;
            await UniTask.WaitUntil(() => SubSystems.TryGet(out readiness), cancellationToken: ct);

            await readiness.WaitUntilAsync(WorldReadyPhase.TileMapLoaded, ct);

            if (!IsServerInitialized || ct.IsCancellationRequested)
                return;

            TileSubSystem tileSubSystem = SubSystems.Get<TileSubSystem>();
            if (tileSubSystem?.CurrentMap == null || tileSubSystem.QueryService == null)
                return;

            if (_simulation != null)
            {
                // Already initialized this epoch — still ensure gate is set after restore.
                readiness.NotifyAtmosReady();
                if (!IsReady)
                {
                    IsReady = true;
                    WhenReady?.Invoke();
                }

                return;
            }

            int gasTypeCount;
            float[] specificHeats = null;
            float[] molarMasses = null;
            if (_gasRegistry != null)
            {
                _gasRegistry.Initialize();
                gasTypeCount = _gasRegistry.GetSlotCount();
                specificHeats = BuildSpecificHeats(_gasRegistry);
                molarMasses = BuildMolarMasses(_gasRegistry);
            }
            else
            {
                Log.Warning(this, "No GasRegistry assigned; using built-in core gas defaults.");
                gasTypeCount = GasDefaults.CoreGasCount;
            }

            _simulation = new AtmosSimulation(
                tileSubSystem.QueryService,
                tileSubSystem.CurrentMap.MapId,
                gasTypeCount,
                specificHeats,
                molarMasses);
            LooseBodies = new AtmosLooseBodies();
            _tileObserver = new AtmosTileObserver(_simulation);
            tileSubSystem.RegisterTileMutationObserver(_tileObserver);

            _pipeRegistry = new GasPipeNetworkRegistry(gasTypeCount, specificHeats);
            _pipeRegistry.RebuildAll(tileSubSystem.CurrentMap);
            _gasMarkers = new AtmosGasMarkers(tileSubSystem.GasMarkers, tileSubSystem.CurrentMap, tileSubSystem.QueryService, gasTypeCount);
            _gasMarkers.FillLines(_pipeRegistry);
            _pipeObserver = new AtmosPipeObserver(tileSubSystem.CurrentMap, _pipeRegistry);
            tileSubSystem.RegisterTileMutationObserver(_pipeObserver);
            _pipeSimulation = new AtmosPipeSimulation(
                _pipeRegistry,
                _simulation,
                specificHeats,
                gasTypeCount,
                _pipeObserver,
                _gasRegistry != null ? BuildToxicGases(_gasRegistry) : 1UL << AtmosConstants.Plasma.Value);

            // Seed any chunks that were created before the observer registered.
            foreach (TileChunkRef chunkRef in tileSubSystem.CurrentMap.GetChunkRefs())
                _simulation.CreateChunk(chunkRef);

            _gasMarkers.FillRooms(_simulation);

            _visualizationBridge?.PublishSnapshot();

            IsReady = true;
            WhenReady?.Invoke();
            readiness.NotifyAtmosReady();

            Log.Information(this, $"Atmos simulation started with {gasTypeCount} gas slots and {_simulation.CellCount} cells.");
        }

        private static float[] BuildSpecificHeats(GasRegistry registry)
        {
            var heats = new float[AtmosConstants.MaxGasTypes];
            foreach (GasDefinition definition in registry.Definitions)
            {
                if (definition.Id < AtmosConstants.MaxGasTypes)
                    heats[definition.Id] = definition.SpecificHeat;
            }

            return heats;
        }

        private static ulong BuildToxicGases(GasRegistry registry)
        {
            ulong toxic = 0UL;
            foreach (GasDefinition definition in registry.Definitions)
            {
                if (definition.IsToxic)
                    toxic |= 1UL << definition.Id;
            }

            return toxic;
        }

        private static float[] BuildMolarMasses(GasRegistry registry)
        {
            var masses = new float[AtmosConstants.MaxGasTypes];
            foreach (GasDefinition definition in registry.Definitions)
            {
                if (definition.Id < AtmosConstants.MaxGasTypes)
                    masses[definition.Id] = definition.MolarMass;
            }

            return masses;
        }

        protected override void OnDestroyed()
        {
            _readinessCts?.Cancel();
            _readinessCts?.Dispose();
            _readinessCts = null;

            if (SubSystems.TryGet(out WorldReadinessSubSystem readiness))
            {
                readiness.PhaseChanged -= HandleReadinessPhaseChanged;
            }

            Channel.Unsubscribe(HandleChannelTick);
            UnregisterSystemsView();
            DisposeSimulation();
            _visualizationBridge = null;
            _clientVisualizationBridge = null;
            _dirtyChunkTracker = null;
            _patchBuilder = null;
            AtmosScorchView.Clear();
            base.OnDestroyed();
        }

        private void DisposeSimulation()
        {
            IsReady = false;
            SimulationPaused = false;
            _chunkResync.Restart();
            Channel.ResetPhase();
            LastTickMilliseconds = 0f;
            SubSystems.TryGet(out TileSubSystem tileSubSystem);
            if (_tileObserver != null)
                tileSubSystem?.UnregisterTileMutationObserver(_tileObserver);
            if (_pipeObserver != null)
                tileSubSystem?.UnregisterTileMutationObserver(_pipeObserver);

            _gasMarkers?.Dispose();
            _gasMarkers = null;
            _simulation?.Dispose();
            _simulation = null;
            ResetScorch();
            LooseBodies = null;
            _tileObserver = null;
            _pipeObserver = null;
            _pipeSimulation = null;
            _pipeRegistry = null;
            _areaPortIndex.Invalidate();
        }

        private void HandleChannelTick()
        {
            EnsureSystemsViewRegistered();
            if (!IsServerInitialized || _simulation == null)
                return;

            SimTick();
        }

        /// <summary>
        /// Server: one atmos tick now, paused or not (the F1 debug step and the map editor's admin step). It fires the
        /// channel, so what samples it per tick (air alarms) steps with the simulation and the tick is counted.
        /// </summary>
        public void StepOnce()
        {
            if (!IsServerInitialized || _simulation == null)
                return;

            Channel.Step();
        }

        public void DebugWakeRegion(TileCoord coord, int radius)
        {
            if (!IsServerInitialized || _simulation == null)
                return;

            _simulation.ActivateRegion(coord, radius);
        }

        public void DebugAddGas(TileCoord coord, GasId gasId, float moles)
        {
            if (!IsServerInitialized || _simulation == null)
                return;

            _simulation.DebugAddMoles(coord, gasId, moles);
        }

        public void DebugAddHeat(TileCoord coord, float deltaKelvin)
        {
            if (!IsServerInitialized || _simulation == null)
                return;

            _simulation.DebugAddHeat(coord, deltaKelvin);
        }

        private void SimTick()
        {
            float started = Time.realtimeSinceStartup;

            using (SimPerformanceMarker.Auto())
            {
                _simulation.Tick(AtmosConstants.TickInterval);
                LastSimulationMilliseconds = (Time.realtimeSinceStartup - started) * 1000f;
                _pipeSimulation?.Tick(AtmosConstants.TickInterval);
                _portRegistry.TickDevices(_pipeSimulation, _simulation, AtmosConstants.TickInterval);
                TickTurfDevices();
                _gasMarkers?.HoldSources(_simulation);
                TickWind();
                TickScorch();
            }

            using (UploadPerformanceMarker.Auto())
            {
                _visualizationBridge?.PublishSnapshot();
            }

            LastTickMilliseconds = (Time.realtimeSinceStartup - started) * 1000f;

            using (NetworkSyncPerformanceMarker.Auto())
            {
                BroadcastDirtyChunks();
            }

            TickCount++;
        }

        /// <summary>
        /// Sends each visually-dirty chunk to observing clients so pure clients (which have no
        /// local <see cref="AtmosSimulation"/>) can build a matching atlas. See
        /// Documents/architecture/2026-07_atmos-client-visualization-sync.md.
        /// Host GPU visuals use <see cref="AtmosVisualizationBridge.PublishSnapshot"/> — skip
        /// patch build/serialize when there are no remote clients.
        /// </summary>
        private void BroadcastDirtyChunks()
        {
            LastPatchChunks = 0;
            if (_dirtyChunkTracker == null || _patchBuilder == null)
                return;

            if (!HasRemoteAtmosClients())
                return;

            _dirtyChunkTracker.Update(_simulation);
            _dirtyChunkTracker.ConsumeDirtyChunks(_dirtyChunkBuffer, MaxPatchesPerTick);
            if (_dirtyChunkBuffer.Count == 0)
                return;

            foreach (Vector2Int chunkKey in _dirtyChunkBuffer)
            {
                if (!_simulation.TryGetChunkIndex(chunkKey, out int chunkIndex))
                    continue;

                AtmosChunkPatch patch = _patchBuilder.Build(_simulation, chunkIndex, chunkKey);
                RpcApplyChunkPatch(AtmosSentWind.Sent(patch, TimeManager.Tick));
                LastPatchChunks++;
            }
        }

        /// <summary>
        /// Pure clients need chunk patches; host-only Play Mode does not (atlas is local).
        /// </summary>
        private bool HasRemoteAtmosClients()
        {
            if (ServerManager == null || ServerManager.Clients.Count == 0)
                return false;

            foreach (NetworkConnection conn in ServerManager.Clients.Values)
            {
                if (conn != null && conn.IsActive && !conn.IsLocalClient)
                    return true;
            }

            return false;
        }

        [ObserversRpc]
        private void RpcApplyChunkPatch(AtmosChunkPatch patch)
        {
            _clientVisualizationBridge?.ApplyChunkPatch(patch);
        }

        /// <summary>One chunk for one client: the Room air resync (<see cref="BeginChunkResync"/>).</summary>
        [TargetRpc]
        private void TargetApplyChunkPatch(NetworkConnection conn, AtmosChunkPatch patch)
        {
            _clientVisualizationBridge?.ApplyChunkPatch(patch);
        }

        public bool TryTransferPipeMoles(
            GasPipeNetworkId networkId,
            GasId gasId,
            float requestedMoles,
            TileCoord turfCell,
            PipeTransferDirection direction,
            out float actuallyMoved)
        {
            actuallyMoved = 0f;
            if (_pipeSimulation == null)
                return false;

            return _pipeSimulation.TryTransferMoles(
                networkId,
                gasId,
                requestedMoles,
                turfCell,
                direction,
                out actuallyMoved);
        }

        public void RegisterPort(IAtmosPortDevice port)
        {
            _portRegistry.Register(port);
            _areaPortIndex.Invalidate();
        }

        public void UnregisterPort(IAtmosPortDevice port)
        {
            _portRegistry.Unregister(port);
            _areaPortIndex.Invalidate();
        }

        /// <summary>
        /// Marks the area→port index dirty after area membership changes (reflood / APC lifecycle).
        /// </summary>
        public void InvalidateAreaPortIndex() => _areaPortIndex.Invalidate();

        /// <summary>
        /// Ensures the area→port index is current, then returns vents/scrubbers for <paramref name="areaId"/>.
        /// </summary>
        public IReadOnlyList<(AtmosPortControllerBase Port, AtmosAreaPortKind Kind)> GetIndexedPortsForArea(AreaId areaId)
        {
            if (!SubSystems.TryGet(out AreaSubSystem areaSubSystem))
            {
                return Array.Empty<(AtmosPortControllerBase, AtmosAreaPortKind)>();
            }

            _areaPortIndex.EnsureBuilt(_portRegistry, areaSubSystem);
            return _areaPortIndex.GetPortsInArea(areaId);
        }

        public bool TryGetCellDebugInfo(TileCoord coord, out AtmosCellDebugInfo info)
        {
            if (_simulation == null)
            {
                info = default;
                return false;
            }

            return _simulation.TryGetCellDebugInfo(coord, out info);
        }

        public bool TryGetPipeDebugInfo(GasPipeSegmentKey segment, out AtmosPipeDebugInfo info)
        {
            info = default;
            if (_pipeRegistry == null
                || !_pipeRegistry.TryGetNetworkForSegment(segment, out GasPipeNetworkId networkId, out GasPipeNetworkRecord record))
            {
                return false;
            }

            int gasTypeCount = _simulation?.GasTypeCount ?? AtmosConstants.DefaultGasCount;
            info = new AtmosPipeDebugInfo
            {
                Exists = true,
                Segment = segment,
                NetworkId = networkId,
                SegmentCount = record.Segments.Count,
                PressureKpa = record.GetPressure(gasTypeCount),
                Temperature = record.Temperature,
                Volume = record.Volume,
                TotalMoles = record.GetTotalMoles(gasTypeCount),
            };
            return true;
        }

        public float GetPipeNetworkMoles(GasPipeNetworkId networkId, GasId gasId)
        {
            if (_pipeRegistry == null
                || !_pipeRegistry.TryGetNetwork(networkId, out GasPipeNetworkRecord record)
                || gasId.Value >= record.Moles.Length)
            {
                return 0f;
            }

            return record.Moles[gasId.Value];
        }
    }
}
