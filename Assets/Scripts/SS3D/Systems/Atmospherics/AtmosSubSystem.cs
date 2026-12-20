using Cysharp.Threading.Tasks;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Core.WorldReadiness;
using SS3D.Logging;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Atmospherics.Visualization;
using SS3D.Systems.Area;
using SS3D.Systems.Substances;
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
        // the station changes at once: what 16 raw whole chunks cost. Chunks over it wait their turn, oldest first.
        private const int MaxPatchBytesPerTick = 16 * AtmosChunkPatch.WireBytes;

        // Room air's resync sends whole chunks, at most this many per call.
        private const int MaxResyncChunksPerCall = 16;

        private AtmosSimulation _simulation;
        private AtmosTileObserver _tileObserver;
        private AtmosPipeObserver _pipeObserver;
        private AtmosPipeSimulation _pipeSimulation;
        private HeatGlowPublisher _heatGlow;
        private GasPipeNetworkRegistry _pipeRegistry;

        /// <summary>
        /// The pipes in trouble, keyed by tile and layer (<see cref="PipeFaultSync.KeyOf"/>), for every client, late joiners
        /// too. One list instead of state on each pipe: a station has thousands of pipes and a handful of these.
        /// </summary>
        private readonly SyncDictionary<Vector3Int, PipeFault> _syncedPipeFaults = new();

        private AtmosGasMarkers _gasMarkers;
        private readonly AtmosPortRegistry _portRegistry = new();
        private readonly AtmosAreaPortIndex _areaPortIndex = new();
        private AtmosVisualizationBridge _visualizationBridge;
        private AtmosClientVisualizationBridge _clientVisualizationBridge;
        private readonly AtmosDirtyChunkTracker _dirtyChunkTracker = new();
        private AtmosChunkPatchBuilder _patchBuilder;
        private readonly ulong[] _changedCells = new ulong[AtmosChunkPatch.ChangedWords];

        // Chunks broadcast whole since the last client began observing: after that, only their changed cells go out.
        private readonly HashSet<Vector2Int> _chunksSentWhole = new();
        private readonly HashSet<int> _remoteClientIds = new();
        private readonly HashSet<int> _remoteClientsSeen = new();
        private CancellationTokenSource _readinessCts;

        public event Action WhenReady;

        public bool IsReady { get; private set; }

        /// <summary>The station's substances; atmos's gases are its <see cref="ReagentRegistry.Gases"/>, by slot.</summary>
        public ReagentRegistry Reagents => SubSystems.TryGet(out SubstancesSubSystem substances) ? substances.Registry : null;
        public float TickInterval => AtmosConstants.TickInterval;
        public AtmosSimulation Simulation => _simulation;
        public AtmosPipeSimulation PipeSimulation => _pipeSimulation;
        public GasPipeNetworkRegistry PipeRegistry => _pipeRegistry;

        /// <summary>Server: the pipes that strain or have burst; null before the simulation starts.</summary>
        public PipeFaultSync PipeFaultSync { get; private set; }

        /// <summary>The same as every peer sees them. Keys are <see cref="PipeFaultSync.KeyOf"/>.</summary>
        public IReadOnlyDictionary<Vector3Int, PipeFault> SyncedPipeFaults => _syncedPipeFaults.Collection;
        public AtmosPortRegistry PortRegistry => _portRegistry;

        /// <summary>
        /// Area → vent/scrubber index. Rebuilds on invalidate (port register or area reflood).
        /// </summary>
        public AtmosAreaPortIndex AreaPortIndex => _areaPortIndex;

        /// <summary>
        /// The atmos channel of <see cref="SimulationClock"/>: the simulation and anything that samples it per tick
        /// (air alarms). World suspension pauses it.
        /// </summary>
        public static SimulationChannel Channel => MatterTick.Atmos;

        /// <summary>The debug pause (<see cref="MatterTick.AirPaused"/>).</summary>
        public bool SimulationPaused { get => MatterTick.AirPaused; set => MatterTick.AirPaused = value; }

        public float LastTickMilliseconds { get; private set; }

        /// <summary>Cost of <see cref="AtmosSimulation.Tick"/> alone in the last tick.</summary>
        public float LastSimulationMilliseconds { get; private set; }

        /// <summary>Chunk patches the last tick sent to clients.</summary>
        public int LastPatchChunks { get; private set; }

        /// <summary>Bytes of chunk patches the last tick sent to each client (<see cref="AtmosChunkPatchSerializer.MeasureBytes"/>).</summary>
        public int LastPatchBytes { get; private set; }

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

            _patchBuilder = new AtmosChunkPatchBuilder();

            if (SubSystems.TryGet(out WorldReadinessSubSystem readiness))
            {
                readiness.PhaseChanged += HandleReadinessPhaseChanged;
            }

            PipeFaultView.AddTo(gameObject);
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
            PipeFaultView.AddTo(gameObject);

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
            _dirtyChunkTracker.Dispose();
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
                BindCellAir(_cellAir);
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
            ReagentRegistry reagents = Reagents;
            if (reagents != null)
            {
                gasTypeCount = AtmosGasTable.SlotCount(reagents);
                specificHeats = AtmosGasTable.SpecificHeats(reagents);
                molarMasses = AtmosGasTable.MolarMasses(reagents);
                if (!AtmosGasTable.CoreSlotsMatch(reagents, out string problem))
                    Log.Error(this, $"The reagent registry's gases are out of order: {problem}. Fire and breathing read the wrong gas.");
            }
            else
            {
                Log.Warning(this, "No reagent registry (SubstancesSubSystem); using built-in core gas defaults.");
                gasTypeCount = GasDefaults.CoreGasCount;
            }

            _simulation = new AtmosSimulation(
                tileSubSystem.QueryService,
                tileSubSystem.CurrentMap.MapId,
                gasTypeCount,
                specificHeats,
                molarMasses,
                AtmosGasReactions.ForServer(reagents));
            LooseBodies = new AtmosLooseBodies();
            _tileObserver = new AtmosTileObserver(_simulation);
            tileSubSystem.RegisterTileMutationObserver(_tileObserver);

            _pipeRegistry = new GasPipeNetworkRegistry(gasTypeCount, specificHeats);
            _pipeRegistry.RebuildAll(tileSubSystem.CurrentMap);
            _gasMarkers = new AtmosGasMarkers(tileSubSystem.GasMarkers, tileSubSystem.CurrentMap, tileSubSystem.QueryService, gasTypeCount);
            _gasMarkers.FillLines(_pipeRegistry);
            _pipeObserver = new AtmosPipeObserver(tileSubSystem.CurrentMap, _pipeRegistry);
            tileSubSystem.RegisterTileMutationObserver(_pipeObserver);
            var cells = new AtmosLedgerSite(_simulation, specificHeats, AtmosLedgerSite.GasSlots(reagents));
            _pipeSimulation = new AtmosPipeSimulation(
                _pipeRegistry,
                cells,
                gasTypeCount,
                _pipeObserver,
                reagents != null ? AtmosGasTable.ToxicGases(reagents) : 1UL << AtmosConstants.Plasma.Value);

            PipeFaultSync = new PipeFaultSync(_pipeSimulation, tileSubSystem.CurrentMap, cells, _syncedPipeFaults);
            _heatGlow = new HeatGlowPublisher(_pipeRegistry, tileSubSystem.CurrentMap, gasTypeCount);

            // Seed any chunks that were created before the observer registered.
            foreach (TileChunkRef chunkRef in tileSubSystem.CurrentMap.GetChunkRefs())
                _simulation.CreateChunk(chunkRef);

            _gasMarkers.FillRooms(_simulation);

            _visualizationBridge?.PublishSnapshot();

            BindCellAir(new AtmosCellAir(cells, tileSubSystem.QueryService));
            IsReady = true;
            WhenReady?.Invoke();
            readiness.NotifyAtmosReady();

            Log.Information(this, $"Atmos simulation started with {gasTypeCount} gas slots and {_simulation.CellCount} cells.");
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
            _dirtyChunkTracker.Dispose();
            _patchBuilder = null;
            AtmosScorchView.Clear();
            base.OnDestroyed();
        }

        private void DisposeSimulation()
        {
            IsReady = false;
            SimulationPaused = false;
            _chunkResync.Restart();
            _chunksSentWhole.Clear();
            Channel.ResetPhase();
            LastTickMilliseconds = 0f;
            SubSystems.TryGet(out TileSubSystem tileSubSystem);
            if (_tileObserver != null)
                tileSubSystem?.UnregisterTileMutationObserver(_tileObserver);
            if (_pipeObserver != null)
                tileSubSystem?.UnregisterTileMutationObserver(_pipeObserver);

            _gasMarkers?.Dispose();
            _gasMarkers = null;
            BindCellAir(null);
            _simulation?.Dispose();
            _simulation = null;
            ResetScorch();
            LooseBodies = null;
            _tileObserver = null;
            _pipeObserver = null;
            _pipeSimulation = null;
            _heatGlow = null;
            PipeFaultSync = null;
            if (IsServerInitialized && _syncedPipeFaults.Count > 0) _syncedPipeFaults.Clear();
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

            MatterTick.StepAir();
        }

        public void DebugWakeRegion(TileCoord coord, int radius)
        {
            if (!IsServerInitialized || _simulation == null)
                return;

            _simulation.ActivateRegion(coord, radius);
        }

        public void DebugAddGas(TileCoord coord, GasId gasId, float moles)
        {
            if (IsServerInitialized && LedgerSite != null)
                LedgerSite.GiveGasNow(coord, gasId, moles, 0f, MatterAccount.Admin);
        }

        public void DebugAddHeat(TileCoord coord, float deltaKelvin)
        {
            if (IsServerInitialized && LedgerSite != null && _simulation.TryGetCellTemperature(coord, out float kelvin))
                LedgerSite.SetKelvinNow(coord, Mathf.Max(0f, kelvin + deltaKelvin), MatterAccount.Admin);
        }

        private void SimTick()
        {
            bool audited = MatterAudit.Begin("SS3D.Atmos.Tick", LedgerSite?.Ledger);
            float started = Time.realtimeSinceStartup;

            using (SimPerformanceMarker.Auto())
            {
                _simulation.Tick(AtmosConstants.TickInterval);
                LedgerSite?.BookOutstanding();
                LastSimulationMilliseconds = (Time.realtimeSinceStartup - started) * 1000f;
                _pipeSimulation?.Tick(AtmosConstants.TickInterval);
                PipeFaultSync?.Faults.Tick(AtmosConstants.TickInterval);
                _portRegistry.TickDevices(_pipeSimulation, _simulation, AtmosConstants.TickInterval);
                TickTurfDevices();
                if (LedgerSite != null) _gasMarkers?.HoldSources(LedgerSite);
                TickWind();
                TickScorch();
            }

            if (audited) MatterAudit.End();
            PipeFaultSync?.Publish();
            _heatGlow?.Tick();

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
        /// A chunk goes out whole the first time, and again after a client starts observing, so the newcomer has every cell of what
        /// changes; after that only its changed cells (a delta). Every client gets every broadcast patch, so each one
        /// holds the cells a delta leaves out. Up to <see cref="MaxPatchBytesPerTick"/> a tick, oldest chunk first.
        /// </summary>
        private void BroadcastDirtyChunks()
        {
            LastPatchChunks = 0;
            LastPatchBytes = 0;
            if (_patchBuilder == null)
                return;

            if (!TrackRemoteAtmosClients(out bool joined))
                return;

            if (joined)
                _chunksSentWhole.Clear();

            _dirtyChunkTracker.Update(_simulation);
            while (LastPatchBytes < MaxPatchBytesPerTick && _dirtyChunkTracker.TryTakeDirtyChunk(out Vector2Int chunkKey))
            {
                if (!_simulation.TryGetChunkIndex(chunkKey, out int chunkIndex))
                    continue;

                _dirtyChunkTracker.TakeChangedCells(chunkIndex, _changedCells);
                bool whole = _chunksSentWhole.Add(chunkKey) || AtmosChunkPatch.Count(_changedCells) == AtmosChunkPatch.CellCount;
                if (!whole && AtmosChunkPatch.Count(_changedCells) == 0)
                    continue;

                AtmosChunkPatch patch = _patchBuilder.Build(_simulation, chunkIndex, chunkKey);
                patch.Changed = whole ? null : _changedCells;
                _dirtyChunkTracker.MarkCellsChanged(chunkIndex, chunkKey, _patchBuilder.FadingCells);
                LastPatchBytes += AtmosChunkPatchSerializer.MeasureBytes(patch);
                RpcApplyChunkPatch(AtmosSentWind.Sent(patch, TimeManager.Tick));
                LastPatchChunks++;
            }
        }

        /// <summary>
        /// Pure clients need chunk patches; host-only Play Mode does not (atlas is local). Also says whether a remote
        /// client started observing this object since the last call: the broadcast reaches observers, so one that
        /// connected but hasn't loaded in yet would miss a whole chunk sent for it.
        /// </summary>
        private bool TrackRemoteAtmosClients(out bool joined)
        {
            joined = false;
            _remoteClientsSeen.Clear();
            if (Observers != null)
            {
                foreach (NetworkConnection conn in Observers)
                {
                    if (conn != null && conn.IsActive && !conn.IsLocalClient)
                    {
                        _remoteClientsSeen.Add(conn.ClientId);
                        joined |= !_remoteClientIds.Contains(conn.ClientId);
                    }
                }
            }

            _remoteClientIds.Clear();
            _remoteClientIds.UnionWith(_remoteClientsSeen);
            return _remoteClientIds.Count > 0;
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
