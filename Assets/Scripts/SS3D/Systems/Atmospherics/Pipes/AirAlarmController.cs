using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Systems.Audio;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Persistence;
using SS3D.Systems.Area;
using SS3D.Systems.Examine;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using System.Collections.Generic;
using SS3D.Systems.Electricity;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    [System.Flags]
    public enum AirAlarmState : byte
    {
        None = 0,
        LowOxygen = 1 << 0,
        HighCarbonDioxide = 1 << 1,
        HighPressure = 1 << 2,
        LowPressure = 1 << 3,
        HighPlasma = 1 << 4,
        HighTemperature = 1 << 5,
        LowTemperature = 1 << 6,
    }

    /// <summary>
    /// Area-scoped turf monitor with networked alarm state (design §6 foundation).
    /// </summary>
    [RequireComponent(typeof(PlacedTileObject))]
    [RequireComponent(typeof(BasicPowerConsumer))]
    [RequireComponent(typeof(ElectricDeviceAdjacencyConnector))]
    public sealed class AirAlarmController : NetworkBehaviour, IAmbientLoopState, IAmbientLoopArea, IEditableSetup, ISetupScope
    {
        /// <summary>Seconds lit and seconds dark for a dangerous room: a fast flash.</summary>
        private const float DangerFlashSeconds = 0.25f;

        /// <summary>Seconds lit and seconds dark while the room fills or drains: a slow blink.</summary>
        private const float TrendBlinkSeconds = 0.6f;

        private static readonly Color NominalEmission = new(0.25f, 2.2f, 0.45f, 1f);
        private static readonly Color RepressurizingEmission = new(0.3f, 0.9f, 3f, 1f);
        private static readonly Color AlarmEmission = new(3f, 0.3f, 0.2f, 1f);

        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [SerializeField]
        private BasicPowerConsumer _powerConsumer;

        [SerializeField]
        private Renderer[] _emissiveRenderers;

        private readonly SyncVar<AirAlarmState> _alarmState = new();

        private readonly SyncVar<AirAlarmIndicator> _indicator = new();

        private readonly SyncVar<float> _samplePressureKpa = new();

        private readonly SyncVar<float> _sampleOxygenFraction = new();

        private readonly SyncVar<float> _sampleCarbonDioxideFraction = new();

        private readonly SyncVar<float> _sampleNitrogenFraction = new();

        private readonly SyncVar<float> _samplePlasmaFraction = new();

        private readonly SyncVar<float> _sampleTemperatureKelvin = new();

        private readonly SyncVar<bool> _hasSample = new();

        private readonly SyncVar<byte> _activeMode = new((byte)AirAlarmPresetMode.Filtering);

        private readonly SyncVar<bool> _warnsOnUnsafeAir = new(true);

        private readonly SyncVar<bool> _readsSensor = new();

        private PlacedTileObject _tileObject;
        private AreaId _areaId;
        private bool _hasArea;
        private EmissiveMaterialSlots _emissiveSlots;
        private bool _powerEventsSubscribed;
        private float _blinkSeconds;
        private Color _blinkEmission;
        private bool _blinkLit;
        private bool _hasTrendSample;
        private float _trendPressureKpa;
        private float _smoothedRateKpaPerSecond;
        private AirAlarmPressureTrend _trend;

        private void Awake()
        {
            _indicator.OnChange += HandleIndicatorChanged;
        }

        /// <summary>It has power, so its reading is one. Dark, it says nothing about its room.</summary>
        public bool IsReporting => IsPowered();

        public AirAlarmState AlarmState => _alarmState.Value;

        /// <summary>The face's state, which also tells the panel whether the room is filling or draining.</summary>
        public AirAlarmIndicator Indicator => _indicator.Value;

        /// <summary>The siren sounds for danger and leaks, not while vents refill a room.</summary>
        public bool IsLoopRunning =>
            (_indicator.Value == AirAlarmIndicator.Danger || _indicator.Value == AirAlarmIndicator.Depressurizing) && IsPowered();

        public AirAlarmPresetMode ActiveMode => (AirAlarmPresetMode)_activeMode.Value;

        /// <summary>
        /// Off, the alarm only shows its readings: no warnings, lights or siren (/tg/'s <c>tlv_no_checks</c>). For a chamber
        /// whose ordinary air would set it off, such as a supermatter's nitrogen.
        /// </summary>
        public bool WarnsOnUnsafeAir => _warnsOnUnsafeAir.Value;

        /// <summary>Its readings come from a <see cref="GasSensorController"/> in its area, not the tile in front of it.</summary>
        public bool ReadsSensor => _readsSensor.Value;

        public AreaId AreaId => _areaId;

        public bool HasArea => _hasArea;

        /// <summary>
        /// The alarm sounds only in its own area (<see cref="AmbientLoopSettings.StaysInArea"/>).
        /// Resolved per call from the client floor cache, since <see cref="ResolveArea"/> reads the
        /// server registry and runs once at start, before a joining client has the floor snapshot.
        /// </summary>
        public bool TryGetLoopArea(out AreaId areaId)
        {
            areaId = default;
            if (_tileObject == null && !TryGetComponent(out _tileObject))
                return false;

            return SubSystems.TryGet(out AreaSubSystem areaSubSystem)
                && areaSubSystem.TryResolveAreaIdForDevice(_tileObject, out areaId);
        }

        public float SamplePressureKpa => _samplePressureKpa.Value;

        public float SampleOxygenFraction => _sampleOxygenFraction.Value;

        public float SampleCarbonDioxideFraction => _sampleCarbonDioxideFraction.Value;

        public float SampleNitrogenFraction => _sampleNitrogenFraction.Value;

        public float SamplePlasmaFraction => _samplePlasmaFraction.Value;

        public float SampleTemperatureKelvin => _sampleTemperatureKelvin.Value;

        public bool HasSample => _hasSample.Value;

        public override void OnStartServer()
        {
            base.OnStartServer();
            Initialize();
            AtmosSubSystem.Channel.Subscribe(ServerSampleTick);
            SceneRegistry<AirAlarmController>.Register(this);
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            Initialize();
            CacheEmissiveMaterials();
            RefreshVisuals();
        }

        public override void OnStopServer()
        {
            AtmosSubSystem.Channel.Unsubscribe(ServerSampleTick);
            SceneRegistry<AirAlarmController>.Unregister(this);
            base.OnStopServer();
        }

        private void OnDestroy()
        {
            AtmosSubSystem.Channel.Unsubscribe(ServerSampleTick);
            SceneRegistry<AirAlarmController>.Unregister(this);
            UnsubscribePowerEvents();
        }

        public string SetupKey => "air-alarm";

        [System.Serializable]
        private sealed class AirAlarmSetup
        {
            [SetupField("Mode", Choices = typeof(AirAlarmPresetMode))]
            public byte preset = (byte)AirAlarmPresetMode.Filtering;

            [SetupField("Warns on unsafe air")]
            public bool warns = true;
        }

        private AirAlarmSetup CurrentSetup() => new() { preset = _activeMode.Value, warns = _warnsOnUnsafeAir.Value };

        public string SetupTitle => "Air alarm";

        public object DescribeSetup() => CurrentSetup();

        public bool ShowsSetupField(string field) => true;

        /// <summary>Switches the room's vents and scrubbers too, as the alarm's panel does (the tracker scopes them in).</summary>
        public void ApplyEditedSetup(object setup)
        {
            if (setup is not AirAlarmSetup alarm)
                return;

            ServerSetWarnsOnUnsafeAir(alarm.warns);
            // Only a changed mode is sent on, or switching the warnings would undo the settings of single devices.
            if (alarm.preset != _activeMode.Value && System.Enum.IsDefined(typeof(AirAlarmPresetMode), alarm.preset))
                ServerSetPresetMode((AirAlarmPresetMode)alarm.preset);
        }

        /// <summary>The preset is the alarm's own setup; the vents and scrubbers it switched save their own settings.</summary>
        public string CaptureSetup() =>
            _activeMode.Value == (byte)AirAlarmPresetMode.Filtering && _warnsOnUnsafeAir.Value ? null : JsonUtility.ToJson(CurrentSetup());

        /// <summary>Sets the preset without dispatching it: the room's devices restore their own saved settings.</summary>
        public void RestoreSetup(string json)
        {
            AirAlarmSetup setup = new();
            if (!string.IsNullOrEmpty(json))
                JsonUtility.FromJsonOverwrite(json, setup);

            _warnsOnUnsafeAir.Value = setup.warns;
            _activeMode.Value = System.Enum.IsDefined(typeof(AirAlarmPresetMode), setup.preset)
                ? setup.preset
                : (byte)AirAlarmPresetMode.Filtering;
        }

        /// <summary>The alarm's panel switches every vent and scrubber in its room.</summary>
        public void CollectSetupScope(List<GameObject> into)
        {
            ResolveArea();
            if (_hasArea)
                AtmosAreaDeviceQuery.ForEachAreaPort(_areaId, (port, _) => into.Add(port.gameObject));
        }

        public void ServerSetPresetMode(AirAlarmPresetMode mode)
        {
            if (this.RefuseOnClient()) return;
            if (!System.Enum.IsDefined(typeof(AirAlarmPresetMode), mode))
                return;

            _activeMode.Value = (byte)mode;
            ResolveArea();
            if (_hasArea)
            {
                AirAlarmPresetDispatcher.ApplyPreset(_areaId, mode);
            }
        }

        public void ServerSetWarnsOnUnsafeAir(bool warns)
        {
            if (this.RefuseOnClient()) return;
            _warnsOnUnsafeAir.Value = warns;
        }

        /// <summary>The vent or scrubber with <paramref name="objectId"/>, if it stands in this alarm's area.</summary>
        public bool ServerTryGetAreaPort(int objectId, out AtmosPortControllerBase port)
        {
            if (this.RefuseOnClient())
            {
                port = default;
                return false;
            }

            return AtmosAreaDeviceQuery.TryResolvePort(objectId, out port, out _) && IsPortInAlarmArea(port);
        }

        private void ServerSampleTick()
        {
            if (this.RefuseOnClient()) return;
            ResolveArea();
            if (!_hasArea || !IsPowered())
            {
                ClearSample(IsPowered());
                return;
            }

            if (!SubSystems.TryGet(out TileSubSystem tileSubSystem)
                || !SubSystems.TryGet(out AtmosSubSystem atmosSubSystem)
                || atmosSubSystem.Simulation == null
                || _tileObject == null)
            {
                ClearSample(true);
                return;
            }

            PlacedTileObject reader = _tileObject;
            GasSensorController sensor = SubSystems.TryGet(out AreaSubSystem areaSubSystem)
                ? GasSensorController.NearestInArea(areaSubSystem, _areaId, transform.position)
                : null;
            _readsSensor.Value = sensor != null;
            if (sensor != null)
            {
                // A dead sensor is no reading. Falling back to the air outside would call a burning chamber safe.
                if (!sensor.IsWorking)
                {
                    ClearSample(true);
                    return;
                }

                reader = sensor.TileObject;
            }

            TileCoord sampleCoord = AreaDeviceTileResolver.GetAirTile(reader, tileSubSystem.QueryService);
            bool sampled = AtmosAreaSampler.TrySampleTile(sampleCoord, atmosSubSystem.Simulation, out AtmosAreaSample sample);

            // A tile with no gas at all gives no sample, and is as empty as a cycle can make it.
            if ((sampled || atmosSubSystem.Simulation.TryGetCellIndex(sampleCoord, out int _))
                && AirAlarmModeRules.CycleHasEmptied(ActiveMode, sampled ? sample.AveragePressureKpa : 0f))
            {
                ServerSetPresetMode(AirAlarmPresetMode.Filtering);
            }

            if (!sampled)
            {
                ClearSample(true);
                return;
            }

            _hasSample.Value = true;
            _samplePressureKpa.Value = sample.AveragePressureKpa;
            _sampleOxygenFraction.Value = sample.OxygenMoleFraction;
            _sampleNitrogenFraction.Value = sample.NitrogenMoleFraction;
            _sampleCarbonDioxideFraction.Value = sample.CarbonDioxideMoleFraction;
            _samplePlasmaFraction.Value = sample.PlasmaMoleFraction;
            _sampleTemperatureKelvin.Value = sample.TemperatureKelvin;

            AirAlarmState next = WarnsOnUnsafeAir ? AirHazard.Evaluate(sample) : AirAlarmState.None;
            _alarmState.Value = next;
            UpdateTrend(sample.AveragePressureKpa);
            _indicator.Value = WarnsOnUnsafeAir
                ? AirAlarmIndicatorRules.Resolve(powered: true, next, _trend)
                : AirAlarmIndicator.Nominal;
        }

        /// <summary>No reading: no flags, no trend. A powered alarm with nothing to read shows plain green.</summary>
        private void ClearSample(bool powered)
        {
            if (this.RefuseOnClient()) return;
            _alarmState.Value = AirAlarmState.None;
            _hasSample.Value = false;
            _hasTrendSample = false;
            _smoothedRateKpaPerSecond = 0f;
            _trend = AirAlarmPressureTrend.Steady;
            _indicator.Value = powered ? AirAlarmIndicator.Nominal : AirAlarmIndicator.Off;
        }

        private void UpdateTrend(float pressureKpa)
        {
            if (this.RefuseOnClient()) return;
            if (_hasTrendSample)
            {
                _smoothedRateKpaPerSecond = AirAlarmIndicatorRules.SmoothRate(
                    _smoothedRateKpaPerSecond, _trendPressureKpa, pressureKpa, AtmosConstants.TickInterval);
            }

            _hasTrendSample = true;
            _trendPressureKpa = pressureKpa;
            _trend = AirAlarmIndicatorRules.ResolveTrend(_smoothedRateKpaPerSecond, _trend);
        }

        public void AppendExamineSections(List<ExamineSection> sections)
        {
            if (sections == null)
                return;

            // The power consumer's own line says it is unpowered; an unpowered alarm reads nothing more.
            if (!IsPowered())
            {
                return;
            }

            if (!_hasArea)
            {
                sections.Add(new ExamineSection("Air alarm: no area assigned — cannot sample environment."));
                return;
            }

            // Alarm state reads at range (coarse device state); the readings are fine print.
            AirAlarmStatus described = AirAlarmStatusText.Describe(true, _hasSample.Value, _alarmState.Value, _indicator.Value, WarnsOnUnsafeAir);
            string key = described.Severity switch
            {
                AirAlarmSeverity.Danger => "danger",
                AirAlarmSeverity.Warning => "warn",
                _ => "good",
            };
            string status = $"<k={key}>{described.Headline.ToLowerInvariant().Replace("co2", "CO₂")}</k>";
            float temperatureC = _sampleTemperatureKelvin.Value - 273.15f;
            AirAlarmState state = _alarmState.Value;
            bool hasLimits = _hasSample.Value && WarnsOnUnsafeAir;
            string pressure = AirAlarmStatusText.TagReading($"{_samplePressureKpa.Value:F1} kPa", hasLimits, state, AirAlarmState.LowPressure | AirAlarmState.HighPressure);
            string temperature = AirAlarmStatusText.TagReading($"{temperatureC:F1}°C", hasLimits, state, AirAlarmState.LowTemperature | AirAlarmState.HighTemperature);
            string oxygen = AirAlarmStatusText.TagReading($"{_sampleOxygenFraction.Value * 100f:F1}%", hasLimits, state, AirAlarmState.LowOxygen);
            string carbonDioxide = AirAlarmStatusText.TagReading($"{_sampleCarbonDioxideFraction.Value * 100f:F2}%", hasLimits, state, AirAlarmState.HighCarbonDioxide);
            string plasma = AirAlarmStatusText.TagReading($"{_samplePlasmaFraction.Value * 100f:F2}%", hasLimits, state, AirAlarmState.HighPlasma);
            sections.Add(new ExamineSection($"Air alarm: {status}."));
            sections.Add(new ExamineSection(
                $"Pressure {pressure}. Temp {temperature}. O₂ {oxygen}. CO₂ {carbonDioxide}. Plasma {plasma}.",
                ExamineBand.Close));
        }

        private void Initialize()
        {
            if (_tileObject == null)
                TryGetComponent(out _tileObject);

            if (_powerConsumer == null)
                TryGetComponent(out _powerConsumer);

            SubscribePowerEvents();
            ResolveArea();
        }

        private void ResolveArea()
        {
            _hasArea = false;
            if (_tileObject == null || !SubSystems.TryGet(out AreaSubSystem areaSubSystem))
                return;

            if (!areaSubSystem.TryGetAreaForDevice(_tileObject, out AreaRecord record))
                return;

            _areaId = record.Id;
            _hasArea = true;
        }

        private bool IsPortInAlarmArea(AtmosPortControllerBase controller)
        {
            if (controller == null || !_hasArea)
            {
                return false;
            }

            if (!controller.TryGetComponent(out PlacedTileObject tileObject))
            {
                return false;
            }

            if (!SubSystems.TryGet(out AreaSubSystem areaSubSystem)
                || !areaSubSystem.TryGetAreaForDevice(tileObject, out AreaRecord record))
            {
                return false;
            }

            return record.Id == _areaId;
        }

        private void SubscribePowerEvents()
        {
            if (_powerEventsSubscribed || _powerConsumer == null)
                return;

            _powerConsumer.OnPowerStatusUpdated += HandlePowerStatusUpdated;
            _powerEventsSubscribed = true;
        }

        private void UnsubscribePowerEvents()
        {
            if (!_powerEventsSubscribed || _powerConsumer == null)
                return;

            _powerConsumer.OnPowerStatusUpdated -= HandlePowerStatusUpdated;
            _powerEventsSubscribed = false;
        }

        private void HandlePowerStatusUpdated(object sender, PowerStatus status)
        {
            RefreshVisuals();
        }

        private void HandleIndicatorChanged(AirAlarmIndicator _, AirAlarmIndicator __, bool asServer)
        {
            if (!asServer)
                RefreshVisuals();
        }

        private void CacheEmissiveMaterials()
        {
            _emissiveSlots ??= new EmissiveMaterialSlots();
            _emissiveSlots.Cache(_emissiveRenderers, GlowsWhenPowered);
        }

        private void RefreshVisuals()
        {
            if (_emissiveSlots == null)
                CacheEmissiveMaterials();

            // Power reaches the client before the server's next sample, so an unpowered alarm goes dark at once.
            AirAlarmIndicator indicator = IsPowered() ? _indicator.Value : AirAlarmIndicator.Off;
            switch (indicator)
            {
                case AirAlarmIndicator.Nominal:
                    SetBlink(0f, Color.black);
                    _emissiveSlots.ApplyEmissionOverride(1f, NominalEmission);
                    break;
                case AirAlarmIndicator.Repressurizing:
                    SetBlink(TrendBlinkSeconds, RepressurizingEmission);
                    break;
                case AirAlarmIndicator.Depressurizing:
                    SetBlink(TrendBlinkSeconds, AlarmEmission);
                    break;
                case AirAlarmIndicator.Danger:
                    SetBlink(DangerFlashSeconds, AlarmEmission);
                    break;
                default:
                    SetBlink(0f, Color.black);
                    _emissiveSlots.ApplyPowered(false);
                    break;
            }
        }

        /// <summary>Blinks the face in <paramref name="emission"/> every <paramref name="seconds"/>; zero stops blinking.</summary>
        private void SetBlink(float seconds, Color emission)
        {
            if (Mathf.Approximately(_blinkSeconds, seconds) && _blinkEmission == emission)
                return;

            CancelInvoke(nameof(ToggleBlink));
            _blinkSeconds = seconds;
            _blinkEmission = emission;
            if (seconds <= 0f)
                return;

            _blinkLit = false;
            InvokeRepeating(nameof(ToggleBlink), 0f, seconds);
        }

        private void ToggleBlink()
        {
            _blinkLit = !_blinkLit;
            _emissiveSlots.ApplyEmissionOverride(1f, _blinkLit ? _blinkEmission : Color.black);
        }

        private bool IsPowered() => AtmosPortPower.IsPowered(_powerConsumer);

        /// <summary>The face of the alarm: materials authored with a glow, not the casing's black emission.</summary>
        public static bool GlowsWhenPowered(Material material) =>
            material.HasProperty(EmissionColorId) && material.GetColor(EmissionColorId).maxColorComponent > 0f;
    }
}
