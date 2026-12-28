using FishNet.Object.Synchronizing;
using SS3D.Systems.Audio;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Tile;
using SS3D.Systems.Electricity;
using System;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// Shared toggle, pipe resolution, animator sync, and port registration for vents and scrubbers.
    /// </summary>
    [RequireComponent(typeof(PlacedTileObject))]
    public abstract class AtmosPortControllerBase : InteractionTargetNetworkBehaviour, IAtmosPortDevice, IToggleable, IEditableSetup
    {
        private static readonly int DeviceActiveId = Animator.StringToHash("deviceActive");

        [SerializeField]
        protected Animator _animator;

        [SerializeField]
        private BasicPowerConsumer _powerConsumer;

        private readonly SyncVar<bool> _enabled = new(true);

        private readonly SyncVar<bool> _animatorActive = new();

        private readonly SyncVar<bool> _portFlowing = new();

        private PlacedTileObject _tileObject;
        private GasPipeNetworkId _networkId = GasPipeNetworkId.None;
        private int _resolvedTopologyVersion = -1;

        public TileCoord OriginTile =>
            _tileObject != null
                ? new TileCoord(_tileObject.MapId, _tileObject.WorldOrigin)
                : default;

        public bool IsEnabled => _enabled.Value;

        public bool IsPortFlowing => _portFlowing.Value;

        public bool IsLoopRunning => _portFlowing.Value;

        public virtual bool TryGetConnectedNetwork(out GasPipeNetworkId networkId)
        {
            networkId = _networkId;
            return !networkId.IsNone;
        }

        /// <summary>
        /// The placed object behind this device.
        /// </summary>
        protected PlacedTileObject TileObject
        {
            get
            {
                // Map load refreshes pipe adjacency before devices start.
                if (_tileObject == null)
                    TryGetComponent(out _tileObject);

                return _tileObject;
            }
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            return System.Array.Empty<IInteraction>();
        }

        public bool GetState() => _enabled.Value;

        /// <summary>
        /// The settings a player can change on this device (on/off, plus each device's own targets), as saved in station
        /// templates. Subclasses extend it with their own fields and pre-fill <see cref="DefaultSetup"/> with their
        /// prefab defaults, so a field missing from saved JSON reads as its default.
        /// </summary>
        [Serializable]
        protected class PortSetup
        {
            [SetupField("On")]
            public bool enabled = true;
        }

        public string SetupKey => "atmos-device";

        /// <summary>This device's settings as a freshly spawned one has them.</summary>
        protected virtual PortSetup DefaultSetup() => new() { enabled = true };

        protected virtual PortSetup CurrentSetup() => new() { enabled = _enabled.Value };

        /// <summary>Server: applies every field of <paramref name="setup"/>, clamped as its setters clamp.</summary>
        protected virtual void ApplySetup(PortSetup setup) => ServerSetEnabled(setup.enabled);

        /// <summary>The Settings panel's heading: the device's name, without its facing.</summary>
        public virtual string SetupTitle => TileObject != null ? TileObject.NameString : name;

        public virtual object DescribeSetup() => CurrentSetup();

        public virtual bool ShowsSetupField(string field) => true;

        public virtual void ApplyEditedSetup(object setup)
        {
            if (setup is PortSetup port)
                ApplySetup(port);
        }

        public string CaptureSetup()
        {
            string current = JsonUtility.ToJson(CurrentSetup());
            return current == JsonUtility.ToJson(DefaultSetup()) ? null : current;
        }

        public void RestoreSetup(string json)
        {
            PortSetup setup = DefaultSetup();
            if (!string.IsNullOrEmpty(json))
                JsonUtility.FromJsonOverwrite(json, setup);

            ApplySetup(setup);
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            Initialize();
            SubSystems.GetOrNull<AtmosSubSystem>()?.RegisterPort(this);
            RefreshAnimatorAuthorityState();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            Initialize();
            if (_powerConsumer != null)
                _powerConsumer.OnPowerStatusUpdated += HandlePowerStatusUpdated;

            ApplyClientVisualState();
        }

        public override void OnStopClient()
        {
            if (_powerConsumer != null)
                _powerConsumer.OnPowerStatusUpdated -= HandlePowerStatusUpdated;

            base.OnStopClient();
        }

        // The device's own state can arrive before its consumer's, and would then be drawn with the old power.
        private void HandlePowerStatusUpdated(object _, PowerStatus __) => ApplyClientVisualState();

        protected override void OnDestroyed()
        {
            if (SubSystems.TryGet(out AtmosSubSystem atmosSubSystem))
                atmosSubSystem.UnregisterPort(this);

            base.OnDestroyed();
        }

        public void Toggle()
        {
            if (this.RefuseOnClient()) return;
            _enabled.Value = !_enabled.Value;
            RefreshAnimatorAuthorityState();
        }

        public void ServerSetEnabled(bool enabled)
        {
            if (this.RefuseOnClient()) return;
            if (_enabled.Value != enabled)
                _enabled.Value = enabled;

            RefreshAnimatorAuthorityState();
        }

        /// <summary>
        /// Server: finds the networks on this device's ports again without running it, so a paused map editor's pipe edit
        /// joins (and caps) the pump it was laid against before time moves.
        /// </summary>
        public void ServerResolvePorts()
        {
            if (IsServerInitialized)
                ResolveConnectedNetwork();
        }

        public void ServerTick(AtmosPipeSimulation pipeSimulation, AtmosSimulation turfSimulation, float deltaTime)
        {
            ResolveConnectedNetwork();

            if (!IsPowered() || IsBroken)
            {
                SetAnimatorActive(false, force: true);
                SetPortFlowing(false, force: true);
                return;
            }

            if (!_enabled.Value)
            {
                SetAnimatorActive(false, force: true);
                SetPortFlowing(false, force: true);
                return;
            }

            if (!TryGetConnectedNetwork(out _))
            {
                SetAnimatorActive(ShouldAnimateWhileIdle());
                SetPortFlowing(false);
                return;
            }

            bool flowed = RunPortTick(pipeSimulation, turfSimulation, deltaTime);
            SetAnimatorActive(true);
            SetPortFlowing(flowed);
        }

        /// <summary>
        /// The pipe lines this device attaches to, in order, on its own tile.
        /// </summary>
        public abstract TileLayer[] PipeLayers { get; }

        protected abstract bool RunPortTick(
            AtmosPipeSimulation pipeSimulation,
            AtmosSimulation turfSimulation,
            float deltaTime);

        protected virtual bool ShouldAnimateWhileIdle() => true;

        /// <summary>It gave out and does nothing until it is repaired (a vent's fan).</summary>
        public virtual bool IsBroken => false;

        /// <summary>
        /// Drops the cached network so the next resolve looks again, for a device whose
        /// <see cref="PipeLayers"/> just changed.
        /// </summary>
        protected void InvalidateConnectedNetwork()
        {
            _networkId = GasPipeNetworkId.None;
            _resolvedTopologyVersion = -1;
        }

        protected virtual void ResolveConnectedNetwork()
        {
            if (!TryGetPipeContext(out TileMap map, out GasPipeNetworkRegistry registry))
                return;

            int topologyVersion = registry.TopologyVersion;
            if (!_networkId.IsNone
                && _resolvedTopologyVersion == topologyVersion
                && registry.TryGetNetwork(_networkId, out _))
            {
                return;
            }

            _networkId = GasPipeNetworkId.None;
            AtmosDevicePipeResolver.TryResolveNetwork(
                map,
                registry,
                new TileCoord(_tileObject.MapId, _tileObject.WorldOrigin),
                PipeLayers,
                out _networkId,
                out _);
            _resolvedTopologyVersion = topologyVersion;
        }

        /// <summary>
        /// Releases up to <paramref name="budgetMoles"/> of a network's mix onto this device's tile,
        /// each gas by its share.
        /// </summary>
        protected bool ReleaseToTurf(
            AtmosPipeSimulation pipeSimulation,
            GasPipeNetworkId networkId,
            GasPipeNetworkRecord network,
            float budgetMoles)
        {
            float totalMoles = network.GetTotalMoles(AtmosConstants.DefaultGasCount);
            if (budgetMoles <= 0f || totalMoles <= 0f)
                return false;

            budgetMoles = Mathf.Min(budgetMoles, totalMoles);
            bool movedAny = false;

            for (int gasId = 0; gasId < AtmosConstants.DefaultGasCount; gasId++)
            {
                float gasMoles = network.Moles[gasId];
                if (gasMoles <= 0f)
                    continue;

                if (pipeSimulation.TryTransferMoles(
                        networkId,
                        new GasId((ushort)gasId),
                        budgetMoles * (gasMoles / totalMoles),
                        OriginTile,
                        PipeTransferDirection.ToTurf,
                        out float moved)
                    && moved > 0f)
                {
                    movedAny = true;
                }
            }

            return movedAny;
        }

        protected bool TryGetPipeContext(out TileMap map, out GasPipeNetworkRegistry registry)
        {
            map = null;
            registry = null;
            if (_tileObject == null
                || !SubSystems.TryGet(out AtmosSubSystem atmosSubSystem))
            {
                return false;
            }

            map = TileMaps.MapOf(_tileObject);
            registry = atmosSubSystem.PipeRegistry;
            return map != null && registry != null;
        }

        private void Initialize()
        {
            if (_tileObject == null)
                TryGetComponent(out _tileObject);

            if (_animator == null)
                _animator = GetComponent<Animator>();

            if (_animator == null)
                _animator = GetComponentInChildren<Animator>(true);
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _enabled.OnChange += HandleEnabledChanged;
            _animatorActive.OnChange += HandleAnimatorActiveChanged;
            _portFlowing.OnChange += HandlePortFlowingChanged;
        }

#if UNITY_EDITOR
        [SerializeField]
        private bool _previewAnimatorInEditor = true;

        protected override void OnEnabled()
        {
            base.OnEnabled();

            if (UnityEngine.Application.isPlaying || !_previewAnimatorInEditor)
                return;

            Initialize();
            ApplyAnimatorState(true);
            ApplyPortFlowingState(false);
        }

        private void Update()
        {
            if (UnityEngine.Application.isPlaying || !_previewAnimatorInEditor || _animator == null)
                return;

            _animator.Update(Time.deltaTime);
        }
#endif

        /// <summary>Server: shows a change to <see cref="IsBroken"/> without waiting for the next tick.</summary>
        protected void RefreshAnimatorAuthorityState()
        {
            if (!IsServerInitialized)
                return;

            if (!IsPowered() || IsBroken || !_enabled.Value)
            {
                SetAnimatorActive(false, force: true);
                SetPortFlowing(false, force: true);
                return;
            }

            ResolveConnectedNetwork();
            bool connected = TryGetConnectedNetwork(out _);
            SetAnimatorActive(connected || ShouldAnimateWhileIdle());
            if (!connected)
                SetPortFlowing(false, force: true);
        }

        /// <summary>
        /// Pressure in the room on this device's tile and in the line it draws on; the line reads 0 with no pipe. False
        /// with no line. Server only (the simulation and the pipe registry live there).
        /// </summary>
        public bool GetPressures(out float roomKpa, out float lineKpa)
        {
            roomKpa = 0f;
            lineKpa = 0f;
            if (!SubSystems.TryGet(out AtmosSubSystem atmos) || atmos.Simulation == null)
                return false;

            roomKpa = atmos.Simulation.GetCellPressure(OriginTile);
            if (!TryGetConnectedNetwork(out GasPipeNetworkId networkId)
                || atmos.PipeRegistry == null
                || !atmos.PipeRegistry.TryGetNetwork(networkId, out GasPipeNetworkRecord network))
                return false;

            lineKpa = network.GetPressure(AtmosConstants.DefaultGasCount);
            return true;
        }

        /// <summary>Whether its power consumer has power (a device with none always does); the systems view badges read it.</summary>
        public bool IsPowered() => AtmosPortPower.IsPowered(_powerConsumer);

        /// <summary>It has a power consumer, so without power it does nothing (Map Check and the Atmos view's room power problem).</summary>
        public bool NeedsPower => _powerConsumer != null;

        private void SetAnimatorActive(bool active, bool force = false)
        {
            if (!force && _animatorActive.Value == active)
                return;

            _animatorActive.Value = active;

            // In edit-mode tests and some editor-only contexts, FishNet may not have a NetworkObject yet.
            if (NetworkObject != null && IsClientInitialized)
                ApplyAnimatorState(active);
        }

        private void SetPortFlowing(bool flowing, bool force = false)
        {
            if (!force && _portFlowing.Value == flowing)
                return;

            _portFlowing.Value = flowing;

            if (NetworkObject != null && IsClientInitialized)
                ApplyPortFlowingState(flowing);
        }

        private void HandleEnabledChanged(bool _, bool __, bool asServer)
        {
            if (!asServer)
                ApplyClientVisualState();
        }

        private void HandleAnimatorActiveChanged(bool _, bool __, bool asServer)
        {
            if (!asServer)
                ApplyClientVisualState();
        }

        private void HandlePortFlowingChanged(bool _, bool __, bool asServer)
        {
            if (!asServer)
                ApplyClientVisualState();
        }

        protected void ApplyClientVisualState()
        {
            if (NetworkObject == null || !IsClientInitialized)
                return;

            ApplyEnabledVisual(_enabled.Value);
            bool deviceActive = _enabled.Value && IsPowered() && _animatorActive.Value;
            bool flowing = _enabled.Value && IsPowered() && _portFlowing.Value;
            ApplyAnimatorState(deviceActive);
            ApplyPortFlowingState(flowing);
            if (HasRunningGlow)
                (_runningGlow ??= AtmosRunningGlow.Create(gameObject)).Show(_enabled.Value && IsPowered(), flowing);
            ApplyRunningVisual(_enabled.Value && IsPowered());
        }

        /// <summary>Client: a device's own on-state visual (the thermomachines' lamps and coil), shown while it is on and powered.</summary>
        protected virtual void ApplyRunningVisual(bool running)
        {
        }

        private AtmosRunningGlow _runningGlow;

        /// <summary>
        /// Whether a status lamp on the body shows the device's state: dark while off or unpowered, amber while on with
        /// nothing moving, green while gas flows (<see cref="AtmosRunningGlow"/>).
        /// </summary>
        protected virtual bool HasRunningGlow => false;

        private void ApplyAnimatorState(bool deviceActive)
        {
            if (_animator == null)
            {
                _animator = GetComponent<Animator>();
                if (_animator == null)
                    _animator = GetComponentInChildren<Animator>(true);
            }

            if (_animator == null)
                return;

            _animator.SetBool(DeviceActiveId, deviceActive);
            if (!deviceActive)
                ApplyDeviceSpecificAnimatorState(false);
        }

        private void ApplyPortFlowingState(bool flowing)
        {
            if (_animator == null)
            {
                _animator = GetComponent<Animator>();
                if (_animator == null)
                    _animator = GetComponentInChildren<Animator>(true);
            }

            if (_animator == null)
                return;

            ApplyDeviceSpecificAnimatorState(flowing);
        }

        protected virtual void ApplyEnabledVisual(bool enabled)
        {
        }

        protected virtual void ApplyDeviceSpecificAnimatorState(bool flowing)
        {
        }
    }
}
