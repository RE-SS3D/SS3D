using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Area;
using SS3D.Systems.Tile.Connections;
using UnityEngine;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// Fixture realtime light + emissive visuals. Server computes lit mode; clients apply a SyncVar
    /// so they do not need the area registry or APC channel lookups the host uses.
    /// </summary>
    public class LightPower : NetworkActor
    {
        public enum FixtureVisual : byte
        {
            Off = 0,
            Normal = 1,
            Emergency = 2,
        }


        [SerializeField]
        private BasicPowerConsumer _consumer;
        [SerializeField]
        private Light _light;
        [SerializeField]
        private Light _fillLight;
        [SerializeField]
        private Renderer[] _emissiveRenderers;
        [SerializeField]
        private bool _respectDevBypass = true;
        [SerializeField]
        [Tooltip("Normal light takes its colour and intensity from the room's light profile (LightProfiles).")]
        private bool _followRoomLightProfile = true;
        [SerializeField]
        private LightFixtureCapability _fixtureCapability = LightFixtureCapability.NormalOnly;

        public LightFixtureCapability FixtureCapability => _fixtureCapability;
        [SerializeField]
        private float _emergencyIntensityMultiplier = 0.35f;
        [SerializeField]
        [Range(0.05f, 1f)]
        private float _emergencyRangeMultiplier = 0.45f;
        [SerializeField]
        private Color _emergencyTint = new Color(1f, 0.25f, 0.2f);
        [SerializeField]
        private LightFixtureBulb _bulb;
        [SerializeField]
        [Tooltip("How long the fixture's own cell keeps it on emergency light once its APC can't.")]
        private float _cellRunSeconds = 600f;
        [SerializeField]
        [Tooltip("How long a flat fixture cell takes to fill again while lit from mains.")]
        private float _cellRechargeSeconds = 600f;

        private readonly SyncVar<FixtureVisual> _fixtureVisual = new();

        /// <summary>The fixture's replicated lit mode (what clients render).</summary>
        public FixtureVisual Visual => _fixtureVisual.Value;

        /// <summary>Server: the fixture's own battery, under the APC's cell.</summary>
        public FixtureEmergencyCell EmergencyCell
        {
            get
            {
                SettleCell();
                return Cell;
            }
        }

        private FixtureEmergencyCell Cell => _cell ??= new FixtureEmergencyCell(_cellRunSeconds, _cellRechargeSeconds);

        /// <summary>
        /// Server: the APC would light it, whatever the bulb (/tg/ <c>has_power()</c>, which a broken light's sparks
        /// need). The emergency cell doesn't count.
        /// </summary>
        public bool ServerHasMainsPower => ShouldBeLit(out _);

        /// <summary>Server: lit by its own cell because the APC can no longer light it.</summary>
        public bool IsOnEmergencyCell => _onCell;

        private FixtureEmergencyCell _cell;
        private bool _onCell;

        /// <summary>Server: it has mains power, but glows low because its area is in a crisis.</summary>
        private bool _dimmedForCrisis;
        private float _lastCellTime = -1f;

        private float _poweredIntensity;
        private float _poweredFillIntensity;
        private float _poweredRange;
        private float _poweredFillRange;
        private Color _poweredLightColor = Color.white;
        private readonly List<Renderer> _emissiveRenderersToUpdate = new();
        private EmissiveMaterialSlots _emissiveSlots;
        private AreaId _areaId;
        private bool _hasArea;
        private bool _areaLightingSubscribed;
        private bool _lightProfilesSubscribed;
        private bool _baselineCached;

        /// <summary>What the lights were last set to, and for which room; null before the first time.</summary>
        private FixtureVisual? _shownVisual;
        private AreaId _shownArea;

        protected override void OnAwake()
        {
            base.OnAwake();
            _fixtureVisual.OnChange += SyncFixtureVisual;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            EnsureBaselineCached();
            SubscribeServerDrivers();
            RefreshVisuals();
            SubSystems.WhenRegistered<AreaSubSystem>(this, SubscribeLate);
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            EnsureBaselineCached();
            TrySubscribeLightProfiles();
            ApplyFixtureVisual(_fixtureVisual.Value);
            SubSystems.WhenRegistered<AreaSubSystem>(this, SubscribeLate);
        }

        protected override void OnEnabled()
        {
            base.OnEnabled();
            SceneRegistry<LightPower>.Register(this);
        }

        protected override void OnDisabled()
        {
            SceneRegistry<LightPower>.Unregister(this);
            base.OnDisabled();
        }

        protected override void OnDestroyed()
        {
            if (_consumer != null)
            {
                _consumer.OnPowerStatusUpdated -= HandlePowerStatusUpdated;
            }

            UnsubscribeServerDrivers();
            UnsubscribeLightProfiles();
            base.OnDestroyed();
        }

        // The area subsystem may register after OnStartClient/OnStartServer. Does nothing for what is subscribed already.
        private void SubscribeLate(AreaSubSystem areas)
        {
            TrySubscribeLightProfiles();
            if (IsServerInitialized)
            {
                TrySubscribeAreaLighting();
            }
        }

        private void EnsureBaselineCached()
        {
            if (_baselineCached)
            {
                return;
            }

            if (_light != null)
            {
                _poweredIntensity = _light.intensity;
                _poweredRange = _light.range;
                _poweredLightColor = _light.color;
            }

            if (_fillLight != null)
            {
                _poweredFillIntensity = _fillLight.intensity;
                _poweredFillRange = _fillLight.range;
            }

            CacheEmissiveMaterials();
            _baselineCached = true;
        }

        private void CacheEmissiveMaterials()
        {
            _emissiveRenderersToUpdate.Clear();

            if (_emissiveRenderers == null || _emissiveRenderers.Length == 0)
            {
                foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
                {
                    if (renderer.gameObject.name is "LightBulb" or "LightTube")
                    {
                        if (renderer != null)
                        {
                            _emissiveRenderersToUpdate.Add(renderer);
                        }
                    }
                }
            }
            else
            {
                foreach (Renderer renderer in _emissiveRenderers)
                {
                    if (renderer != null)
                    {
                        _emissiveRenderersToUpdate.Add(renderer);
                    }
                }
            }

            _emissiveSlots ??= new EmissiveMaterialSlots();
            _emissiveSlots.Cache(_emissiveRenderersToUpdate);
        }

        private void SubscribeServerDrivers()
        {
            if (!IsServerInitialized)
            {
                return;
            }

            if (_consumer != null)
            {
                _consumer.OnPowerStatusUpdated -= HandlePowerStatusUpdated;
                _consumer.OnPowerStatusUpdated += HandlePowerStatusUpdated;
            }

            TrySubscribeAreaLighting();
            TrySubscribeLightProfiles();
        }

        private void UnsubscribeServerDrivers()
        {
            UnsubscribeAreaLighting();
        }

        private void CacheAreaId()
        {
            _hasArea = false;
            if (_consumer?.TileObject == null || !SubSystems.TryGet(out AreaSubSystem areaSubSystem))
            {
                return;
            }

            if (areaSubSystem.TryResolveAreaIdForDevice(_consumer.TileObject, out AreaId areaId))
            {
                _hasArea = true;
                _areaId = areaId;
                return;
            }

            // Host registry path (TryResolve already tries this; kept for clarity if cache lags).
            if (areaSubSystem.TryGetAreaForDevice(_consumer.TileObject, out AreaRecord record))
            {
                _hasArea = true;
                _areaId = record.Id;
            }
        }

        private void TrySubscribeAreaLighting()
        {
            if (_areaLightingSubscribed || !SubSystems.TryGet(out AreaSubSystem areaSubSystem))
            {
                return;
            }

            areaSubSystem.OnAreaLightingStateChanged += HandleAreaLightingStateChanged;
            areaSubSystem.OnAreaLightingSwitchChanged += HandleAreaLightingSwitchChanged;
            AreaCrisis.Changed += ServerRefreshIn;
            _areaLightingSubscribed = true;
            CacheAreaId();
        }

        /// <summary>Host and clients: re-colour when the room's profile or the fixture's room changes. Never per tick.</summary>
        private void TrySubscribeLightProfiles()
        {
            if (_lightProfilesSubscribed || !_followRoomLightProfile || !SubSystems.TryGet(out AreaSubSystem areaSubSystem))
            {
                return;
            }

            areaSubSystem.AreaProfilesChanged += HandleRoomLightChanged;
            areaSubSystem.OnAreaVisualsDirty += HandleRoomLightChanged;
            _lightProfilesSubscribed = true;
            HandleRoomLightChanged();
        }

        private void UnsubscribeLightProfiles()
        {
            if (!_lightProfilesSubscribed || !SubSystems.TryGet(out AreaSubSystem areaSubSystem))
            {
                return;
            }

            areaSubSystem.AreaProfilesChanged -= HandleRoomLightChanged;
            areaSubSystem.OnAreaVisualsDirty -= HandleRoomLightChanged;
            _lightProfilesSubscribed = false;
        }

        private void HandleRoomLightChanged()
        {
            if (!_baselineCached)
            {
                return;
            }

            // Membership may have changed (repaint, reflood): find the room again. On the server that can change whether it
            // is lit; a client re-applies the colour only.
            CacheAreaId();
            RefreshVisuals();
        }

        private void UnsubscribeAreaLighting()
        {
            AreaCrisis.Changed -= ServerRefreshIn;
            if (!_areaLightingSubscribed || !SubSystems.TryGet(out AreaSubSystem areaSubSystem))
            {
                return;
            }

            areaSubSystem.OnAreaLightingStateChanged -= HandleAreaLightingStateChanged;
            areaSubSystem.OnAreaLightingSwitchChanged -= HandleAreaLightingSwitchChanged;
            _areaLightingSubscribed = false;
        }

        private void HandlePowerStatusUpdated(object sender, PowerStatus newStatus)
        {
            if (IsServerInitialized)
            {
                RefreshVisuals();
            }
        }

        private void HandleAreaLightingStateChanged(AreaId areaId, AreaLightingState state) => ServerRefreshIn(areaId);

        // Off at the wall, its own cell must not take over: a dark room's state doesn't change with the switch.
        private void HandleAreaLightingSwitchChanged(AreaId areaId, bool on) => ServerRefreshIn(areaId);

        private void ServerRefreshIn(AreaId areaId)
        {
            if (!IsServerInitialized)
            {
                return;
            }

            if (!_hasArea)
            {
                CacheAreaId();
            }

            if (_hasArea && _areaId == areaId)
            {
                RefreshVisuals();
            }
        }

        /// <summary>Server, each electricity tick while <see cref="IsOnEmergencyCell"/>: goes dark once its cell is flat.</summary>
        internal void ServerRunOnCell()
        {
            SettleCell();
            if (!Cell.CanLight)
            {
                RefreshVisuals();
            }
        }

        /// <summary>
        /// Server: works the light out again without being told of a change (<see cref="LightFixtureTicker"/>). True when it
        /// was out of date, so something changed it and didn't say.
        /// </summary>
        internal bool ServerRecheck()
        {
            bool wasOnCell = _onCell;
            FixtureVisual next = ServerSyncFixtureVisual();
            if (_shownVisual == next && _shownArea == _areaId && _onCell == wasOnCell)
            {
                return false;
            }

            ApplyFixtureVisual(next);
            return true;
        }

        // Books the time since the last call to the cell, by what lit the fixture over it: mains fill it, running on it drains
        // it. Called before anything changes what lights it, and before the cell is read.
        private void SettleCell()
        {
            if (!IsServerInitialized)
            {
                return;
            }

            float now = Time.time;
            float seconds = _lastCellTime < 0f ? 0f : now - _lastCellTime;
            _lastCellTime = now;
            if (_onCell)
            {
                Cell.Drain(seconds);
            }
            else if (_fixtureVisual.Value == FixtureVisual.Normal || _dimmedForCrisis)
            {
                Cell.OnMains(seconds);
            }
        }

        public static void RefreshAllFixtures()
        {
            foreach (LightPower fixture in SceneRegistry<LightPower>.All)
            {
                fixture.RefreshVisuals();
            }
        }

        /// <summary>
        /// Server: recompute and sync. Client: re-apply the last synced visual.
        /// </summary>
        public void RefreshVisuals()
        {
            EnsureBaselineCached();

            if (!IsServerInitialized)
            {
                ApplyFixtureVisual(_fixtureVisual.Value);
                return;
            }

            ApplyFixtureVisual(ServerSyncFixtureVisual());
        }

        private FixtureVisual ServerSyncFixtureVisual()
        {
            SettleCell();
            FixtureVisual next = ComputeFixtureVisual();
            if (_fixtureVisual.Value != next)
            {
                _fixtureVisual.Value = next;
            }

            return next;
        }

        private void SyncFixtureVisual(FixtureVisual _, FixtureVisual next, bool asServer)
        {
            if (!asServer)
            {
                EnsureBaselineCached();
                ApplyFixtureVisual(next);
            }
        }

        private FixtureVisual ComputeFixtureVisual()
        {
            _dimmedForCrisis = false;
            if (_bulb == null)
            {
                TryGetComponent(out _bulb);
            }

            if (_bulb != null && !LightBulbRules.CanEmit(_bulb.State))
            {
                _onCell = false;
                return FixtureVisual.Off;
            }

            if (ShouldBeLit(out bool useEmergencyVisuals))
            {
                _onCell = false;
                _dimmedForCrisis = !useEmergencyVisuals && _hasArea && AreaCrisis.IsIn(_areaId)
                    && _fixtureCapability == LightFixtureCapability.EmergencyCapable;
                return useEmergencyVisuals || _dimmedForCrisis ? FixtureVisual.Emergency : FixtureVisual.Normal;
            }

            // The APC can't light it (cell flat, lighting shed or switched off at the APC, APC broken or gone):
            // the fixture's own cell takes over until it runs down. The wall switch is a choice, not a power cut.
            _onCell = _fixtureCapability == LightFixtureCapability.EmergencyCapable
                && Cell.CanLight
                && !IsSwitchedOffAtWall();
            return _onCell ? FixtureVisual.Emergency : FixtureVisual.Off;
        }

        private void ApplyFixtureVisual(FixtureVisual visual)
        {
            _shownVisual = visual;
            _shownArea = _areaId;
            switch (visual)
            {
                case FixtureVisual.Normal:
                    TurnLightOnNormal();
                    break;
                case FixtureVisual.Emergency:
                    TurnLightOnEmergency();
                    break;
                default:
                    TurnLightOff();
                    break;
            }
        }

        private bool ShouldBeLit(out bool useEmergencyVisuals)
        {
            useEmergencyVisuals = false;

            if (_consumer == null)
            {
                return false;
            }

            CacheAreaId();

            if (!IsFixtureLightingChannelOpen())
            {
                return false;
            }

            AreaLightingState areaState = AreaLightingState.Normal;
            bool hasAreaContext = _hasArea;
            if (_hasArea
                && SubSystems.TryGet(out AreaSubSystem areaSubSystem)
                && areaSubSystem.TryGetLightingState(_areaId, out areaState))
            {
                // Use derived area lighting state.
            }
            else if (_hasArea)
            {
                // Server registry path before first derive: treat as powered-area Normal.
                areaState = AreaLightingState.Normal;
            }
            else if (_respectDevBypass && LightingDevBypass.IsActive)
            {
                // Manual place / no APC flood: bypass still lights fixtures (grid-free glow).
                useEmergencyVisuals = false;
                return true;
            }
            else
            {
                return false;
            }

            if (areaState == AreaLightingState.Dark)
            {
                return false;
            }

            PowerStatus consumerStatus = _consumer.PowerStatus;
            if (_respectDevBypass && LightingDevBypass.IsActive)
            {
                consumerStatus = PowerStatus.Powered;
            }

            return AreaLightFixturePolicy.ShouldEmitLight(
                hasAreaContext,
                areaState,
                _fixtureCapability,
                consumerStatus,
                out useEmergencyVisuals);
        }

        private bool IsSwitchedOffAtWall()
        {
            return _hasArea
                && SubSystems.TryGet(out AreaSubSystem areaSubSystem)
                && areaSubSystem.TryGetAreaLightingSwitchOn(_areaId, out bool on)
                && !on;
        }

        private bool IsFixtureLightingChannelOpen()
        {
            if (_consumer is not IElectricDevice device)
            {
                return _respectDevBypass && LightingDevBypass.IsActive;
            }

            if (!SubSystems.TryGet(out AreaSubSystem areaSubSystem))
            {
                return _respectDevBypass && LightingDevBypass.IsActive;
            }

            if (_hasArea && areaSubSystem.TryGetArea(_areaId, out AreaRecord room) && room.NeedsNoPower)
            {
                return true;
            }

            if (areaSubSystem.TryGetEffectiveApcForDevice(device, out IApcChannelSource apc))
            {
                return PowerGate.IsChannelEnabled(_consumer.Channel, apc.Channels);
            }

            return _respectDevBypass && LightingDevBypass.IsActive;
        }

        private void TurnLightOnNormal()
        {
            if (!_followRoomLightProfile)
            {
                ApplyLightState(_light, _poweredIntensity, _poweredRange, _poweredLightColor);
                ApplyLightState(_fillLight, _poweredFillIntensity, _poweredFillRange, _poweredLightColor);
                SetEmissiveState(1f, Color.white);
                return;
            }

            LightProfile profile = LightProfiles.Resolve(ResolveRoomLightProfileId());
            LightProfiles.ComposeNormal(profile, _poweredIntensity, out Color lightColor, out float intensity, out Color emissionTint);
            LightProfiles.ComposeNormal(profile, _poweredFillIntensity, out _, out float fillIntensity, out _);

            ApplyLightState(_light, intensity, _poweredRange, lightColor);
            ApplyLightState(_fillLight, fillIntensity, _poweredFillRange, lightColor);

            SetEmissiveState(1f, emissionTint);
        }

        /// <summary>The room's effective profile id; clients find their room from the synced floor cache.</summary>
        private string ResolveRoomLightProfileId()
        {
            if (!_hasArea)
            {
                CacheAreaId();
            }

            if (_hasArea
                && SubSystems.TryGet(out AreaSubSystem areaSubSystem)
                && areaSubSystem.TryGetLightProfileId(_areaId, out string profileId))
            {
                return profileId;
            }

            return LightProfiles.FallbackId;
        }

        private void TurnLightOnEmergency()
        {
            float emergencyIntensity = _poweredIntensity * _emergencyIntensityMultiplier;
            float emergencyRange = _poweredRange * _emergencyRangeMultiplier;
            ApplyLightState(_light, emergencyIntensity, emergencyRange, _emergencyTint);
            ApplyLightState(_fillLight, 0f, _poweredFillRange, _emergencyTint, enabled: false);

            SetEmissiveState(_emergencyIntensityMultiplier, _emergencyTint);
        }

        private void TurnLightOff()
        {
            ApplyLightState(_light, 0f, _poweredRange, _poweredLightColor, enabled: false);
            ApplyLightState(_fillLight, 0f, _poweredFillRange, _poweredLightColor, enabled: false);

            SetEmissiveState(0f, Color.black);
        }

        private static void ApplyLightState(Light light, float intensity, float range, Color color, bool enabled = true)
        {
            if (light == null)
            {
                return;
            }

            light.intensity = intensity;
            light.range = range;
            light.color = color;
            light.enabled = enabled && intensity > 0f;
        }

        /// <summary>Each emissive material's own powered values, lumin scaled and emission tinted.</summary>
        private void SetEmissiveState(float luminScale, Color emissionTint)
        {
            if (_emissiveSlots == null)
                CacheEmissiveMaterials();

            _emissiveSlots.Apply(luminScale, emissionTint);
        }
    }
}
