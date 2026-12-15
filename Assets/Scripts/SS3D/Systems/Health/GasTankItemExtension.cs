using System;
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Audio;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// A finite gas supply for internals and oxygen treatment (Documents/design/armor.md §3), extended with
    /// structural leakage, thermal/pressure simulation, and rupture (/tg/ <c>tanks.dm</c>).
    /// The server owns the moles, temperature, and puncture leaks; clients see fill, pressure, leak level, and holes.
    /// Continues leaking onto the carrier's current tile while held, equipped, or dropped.
    /// </summary>
    public class GasTankItemExtension : NetworkBehaviour, IExamineContentProvider, IAtmosTurfDevice,
        IGasLeakVfxSource, IAmbientLoopState
    {
        private const float BurstVolume = 0.85f;
        private const float BurstMinRange = 1.5f;
        private const float BurstMaxRange = 20f;
        private const float AmbientDeadbandK = 5f;

        [SerializeField] private GasTankMix _contents;

        [SerializeField]
        [Tooltip("Nominal internal gas volume in SS3D tile units (2.5 = 1 tile). Tuned so spawn moles match /tg/ pressures.")]
        private float _volume = HandheldTankRules.OxygenTankVolume;

        [SerializeField]
        private float _initialTemperatureK = AtmosConstants.StandardTemperature;

        private readonly SyncVar<float> _fill = new(1f);
        private readonly SyncVar<float> _pressureKpa = new();
        private readonly SyncVar<byte> _leakFlow = new();
        private readonly SyncVar<bool> _burst = new();
        private readonly SyncVar<byte> _gas = new(GasCanister.NoGas);
        private readonly SyncVar<bool> _dented = new();
        private readonly SyncList<CanisterHole> _holes = new();

        private float _capacity;
        private float _temperatureK = AtmosConstants.StandardTemperature;
        private float _casingIntegrity = 1f;
        private bool _initialized;
        private bool _registered;
        private bool _dumpPending;
        private Item _item;

        /// <summary>Server: raised when internal overpressure or ambient heat damages the tank casing.</summary>
        public event Action<float> OnServerStressDamage;

        /// <summary>Server: raised when internal pressure exceeds <see cref="HandheldTankRules.FragmentPressureKpa"/>.</summary>
        public event Action<float, float> OnServerOverpressureRupture;

        public float Fill => _fill.Value;

        public bool IsEmpty => _burst.Value || _fill.Value <= 0f;

        /// <summary>Current mix. Server only: clients keep the prefab's starting values.</summary>
        public GasTankMix Contents => _contents;

        /// <summary>Synced internal gas pressure in kPa.</summary>
        public float PressureKpa => _pressureKpa.Value;

        /// <summary>Server: current internal gas temperature in Kelvin.</summary>
        public float ServerTemperatureK => _temperatureK;

        public float Volume => _volume;

        public bool IsBurst => _burst.Value;

        public byte Gas => _gas.Value;

        public float ValveFlow => 0f;

        public float LeakFlow => _leakFlow.Value / 255f;

        public Transform ValveNozzle => transform;

        public IReadOnlyList<CanisterHole> Holes => _holes;

        public float JetScale => 0.45f;

        public Vector3 BurstOffset => Vector3.up * 0.12f;

        public bool IsLoopRunning => !_burst.Value && _leakFlow.Value > 0;

        private void Awake()
        {
            _item = GetComponent<Item>();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            ServerInitialize();
            if (!_registered && SubSystems.TryGet(out AtmosSubSystem atmos))
            {
                atmos.RegisterTurfDevice(this);
                _registered = true;
            }
        }

        public override void OnStopServer()
        {
            if (_registered && SubSystems.TryGet(out AtmosSubSystem atmos))
            {
                atmos.UnregisterTurfDevice(this);
            }

            _registered = false;
            base.OnStopServer();
        }

        /// <summary>Server / EditMode: initializes capacity, temperature, dominant gas, and synced pressure.</summary>
        public void ServerInitialize()
        {
            if (_initialized)
                return;

            _initialized = true;
            _capacity = _contents.TotalMoles;
            _temperatureK = _initialTemperatureK > 0f ? _initialTemperatureK : AtmosConstants.StandardTemperature;
            if (_volume <= 0f)
                _volume = HandheldTankRules.OxygenTankVolume;

            SyncGasMetadata();
        }

        /// <summary>Server / EditMode: draws <paramref name="moles"/> for internals breathing or oxygen treatment.</summary>
        public void ServerDraw(float moles)
        {
            if (!CanWrite() || _burst.Value || moles <= 0f)
                return;

            ServerInitialize();
            _contents = _contents.Without(moles);
            SyncGasMetadata();
        }

        /// <summary>Server / EditMode: sets internal gas mix and temperature directly (e.g. heating/overpressure tests).</summary>
        public void ServerSetGasState(GasTankMix mix, float temperatureK)
        {
            if (!CanWrite())
                return;

            ServerInitialize();
            _contents = mix;
            if (mix.TotalMoles > _capacity)
                _capacity = mix.TotalMoles;

            _temperatureK = Mathf.Max(AtmosConstants.SpaceTemperature, temperatureK);
            SyncGasMetadata();
        }

        /// <summary>Server: updates casing integrity fraction (0–1) pushed from <c>GasTankDamageLink</c>.</summary>
        public void ServerSetCasingIntegrity(float fraction, bool dented)
        {
            _casingIntegrity = Mathf.Clamp01(fraction);
            if (CanWrite() && _dented.Value != dented)
                _dented.Value = dented;
        }

        /// <summary>Server: records a directional puncture hole where a projectile or blade struck the tank.</summary>
        public void ServerPuncture(Vector3 worldPoint, Vector3 worldNormal)
        {
            if (_burst.Value || _holes.Count >= HandheldTankRules.MaxHoles || !CanWrite())
                return;

            _holes.Add(new CanisterHole
            {
                LocalPoint = transform.InverseTransformPoint(worldPoint),
                LocalNormal = transform.InverseTransformDirection(worldNormal).normalized,
            });
        }

        /// <summary>Server: applies a heat spike from flame, blast, or spark exposure on this tank's tile.</summary>
        public void ServerExposeHeat(float sourceTemperatureK)
        {
            if (_burst.Value || !CanWrite())
                return;

            ServerInitialize();
            float next = HandheldTankRules.ApplyHeatSpike(_temperatureK, sourceTemperatureK);
            if (next > _temperatureK)
            {
                _temperatureK = next;
                SyncPressure();
            }
        }

        /// <summary>Server: resolves the tank's live world position even while held, equipped, or stored.</summary>
        public Vector3 ResolveWorldPosition()
        {
            if (_item == null)
                _item = GetComponent<Item>();

            if (_item != null && _item.Container != null)
                return _item.Container.transform.position;

            return transform.position;
        }

        /// <summary>
        /// Server: ruptures the tank once, marking it burst and queuing (or immediately releasing when
        /// <paramref name="simulation"/> is supplied) all remaining gas into the atmosphere.
        /// </summary>
        public bool ServerBurst(out float releasedMoles, out float burstPressureKpa, AtmosSimulation simulation = null,
            TileCoord coord = default)
        {
            releasedMoles = 0f;
            burstPressureKpa = 0f;
            if (_burst.Value || !CanWrite())
                return false;

            ServerInitialize();
            releasedMoles = _contents.TotalMoles;
            burstPressureKpa = CurrentPressureKpa();

            _burst.Value = true;
            _leakFlow.Value = 0;
            _pressureKpa.Value = 0f;
            _fill.Value = 0f;

            if (simulation != null)
            {
                ReleaseIntoAtmos(simulation, coord, _contents.TotalMoles);
                simulation.ActivateRegion(coord, 1);
                _dumpPending = false;
            }
            else if (releasedMoles > 0f)
            {
                _dumpPending = true;
            }

            if (NetworkObject != null && NetworkObject.IsSpawned && SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, CanisterAudioTrackIds.Burst, ResolveWorldPosition() + Vector3.up * 0.2f,
                    null, false, BurstVolume, UnityEngine.Random.Range(0.95f, 1.12f), BurstMinRange, BurstMaxRange);
            }

            return true;
        }

        /// <summary>Atmos tick (5 Hz) on the server: conducts heat, checks overpressure, and leaks gas into current tile.</summary>
        public void ServerTick(AtmosSimulation turfSimulation, float deltaTime)
        {
            if (turfSimulation == null || deltaTime <= 0f || !CanWrite())
                return;

            ServerInitialize();

            if (_burst.Value)
            {
                if (_dumpPending)
                {
                    _dumpPending = false;
                    if (TryResolveCoord(out TileCoord dumpCoord) && turfSimulation.TryGetCellTemperature(dumpCoord, out _))
                    {
                        ReleaseIntoAtmos(turfSimulation, dumpCoord, _contents.TotalMoles);
                        turfSimulation.ActivateRegion(dumpCoord, 1);
                    }
                    else
                    {
                        _contents = default;
                    }
                }

                return;
            }

            if (!TryResolveCoord(out TileCoord coord) || !turfSimulation.TryGetCellTemperature(coord, out float roomTempK))
                return;

            float pressure = CurrentPressureKpa();
            bool hasGas = _contents.TotalMoles > 0.0001f;

            // Fast early-out: intact, unpunctured, non-overpressurized tank in normal room air does zero work.
            if (_holes.Count == 0
                && _casingIntegrity >= HandheldTankRules.LeakIntegrityThreshold
                && pressure < HandheldTankRules.LeakPressureKpa
                && roomTempK < HandheldTankRules.ThermalDamageStartK
                && Mathf.Abs(roomTempK - _temperatureK) < AmbientDeadbandK)
            {
                if (_leakFlow.Value != 0)
                    _leakFlow.Value = 0;

                return;
            }

            _temperatureK = HandheldTankRules.ConductTemperature(_temperatureK, roomTempK, deltaTime);
            pressure = CurrentPressureKpa();

            if (HandheldTankRules.ShouldFragmentImmediately(pressure, _contents.TotalMoles))
            {
                OnServerOverpressureRupture?.Invoke(pressure, _contents.TotalMoles);
                if (_burst.Value)
                    return;
            }

            float stressPerSecond = HandheldTankRules.ComputeStressDamagePerSecond(pressure, roomTempK);
            if (stressPerSecond > 0f)
            {
                OnServerStressDamage?.Invoke(stressPerSecond * deltaTime);
                if (_burst.Value)
                    return;
            }

            float leakRate = HandheldTankRules.ComputeLeakRate(_casingIntegrity, _holes.Count, pressure);
            float released = 0f;
            if (hasGas && leakRate > 0f)
            {
                float roomPressureKpa = turfSimulation.GetCellPressure(coord);
                float toRelease = HandheldTankRules.ComputeLeakMoles(
                    _contents.TotalMoles, pressure, roomPressureKpa, _temperatureK, leakRate, deltaTime);
                if (toRelease > 0f)
                {
                    released = ReleaseIntoAtmos(turfSimulation, coord, toRelease);
                    if (released > 0f)
                        turfSimulation.ActivateRegion(coord, 1);
                }
            }

            SetLeakFlow(released / deltaTime);
        }

        /// <summary>EditMode / direct tick helper when the caller supplies the tile coordinate explicitly.</summary>
        public float ServerTickAt(AtmosSimulation turfSimulation, TileCoord coord, float deltaTime)
        {
            if (turfSimulation == null || deltaTime <= 0f || !CanWrite())
                return 0f;

            ServerInitialize();
            if (_burst.Value)
            {
                if (!_dumpPending)
                    return 0f;

                _dumpPending = false;
                float dumped = ReleaseIntoAtmos(turfSimulation, coord, _contents.TotalMoles);
                if (dumped > 0f)
                    turfSimulation.ActivateRegion(coord, 1);
                return dumped;
            }

            if (!turfSimulation.TryGetCellTemperature(coord, out float roomTempK))
                return 0f;

            _temperatureK = HandheldTankRules.ConductTemperature(_temperatureK, roomTempK, deltaTime);
            float pressure = CurrentPressureKpa();

            if (HandheldTankRules.ShouldFragmentImmediately(pressure, _contents.TotalMoles))
            {
                OnServerOverpressureRupture?.Invoke(pressure, _contents.TotalMoles);
                if (_burst.Value)
                    return 0f;
            }

            float stressPerSecond = HandheldTankRules.ComputeStressDamagePerSecond(pressure, roomTempK);
            if (stressPerSecond > 0f)
            {
                OnServerStressDamage?.Invoke(stressPerSecond * deltaTime);
                if (_burst.Value)
                    return 0f;
            }

            float leakRate = HandheldTankRules.ComputeLeakRate(_casingIntegrity, _holes.Count, pressure);
            float released = 0f;
            if (_contents.TotalMoles > 0.0001f && leakRate > 0f)
            {
                float roomPressureKpa = turfSimulation.GetCellPressure(coord);
                float toRelease = HandheldTankRules.ComputeLeakMoles(
                    _contents.TotalMoles, pressure, roomPressureKpa, _temperatureK, leakRate, deltaTime);
                if (toRelease > 0f)
                {
                    released = ReleaseIntoAtmos(turfSimulation, coord, toRelease);
                    if (released > 0f)
                        turfSimulation.ActivateRegion(coord, 1);
                }
            }

            SetLeakFlow(released / deltaTime);
            return released;
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (_burst.Value)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineTankKeys.Burst, ExamineTankKeys.BurstFallback)));
                return;
            }

            bool low = _fill.Value < ExamineTankKeys.LowFraction;
            int percent = Mathf.CeilToInt(_fill.Value * 100f);
            sections.Add(new ExamineSection(
                ExamineText.Get(
                    low ? ExamineTankKeys.FillLow : ExamineTankKeys.Fill,
                    low ? ExamineTankKeys.FillLowFallback : ExamineTankKeys.FillFallback,
                    percent),
                ExamineBand.Close));

            if (_pressureKpa.Value >= HandheldTankRules.LeakPressureKpa)
            {
                sections.Add(new ExamineSection(
                    ExamineText.Get(ExamineTankKeys.Overpressurized, ExamineTankKeys.OverpressurizedFallback)));
            }

            if (_leakFlow.Value > 0)
            {
                sections.Add(new ExamineSection(
                    ExamineText.Get(ExamineTankKeys.Leaking, ExamineTankKeys.LeakingFallback)));
            }
            else if (_dented.Value)
            {
                sections.Add(new ExamineSection(
                    ExamineText.Get(ExamineTankKeys.Dented, ExamineTankKeys.DentedFallback)));
            }
        }

        private float CurrentPressureKpa() =>
            HandheldTankRules.ComputePressureKpa(_contents.TotalMoles, _temperatureK, _volume);

        private float ReleaseIntoAtmos(AtmosSimulation simulation, TileCoord coord, float requestedMoles)
        {
            float total = _contents.TotalMoles;
            if (total <= 0f || requestedMoles <= 0f)
                return 0f;

            float take = Mathf.Min(requestedMoles, total);
            float share = take / total;
            float o2 = _contents.OxygenMoles * share;
            float plasma = _contents.PlasmaMoles * share;

            _contents = _contents.Without(take);

            if (o2 > 0f)
                simulation.TryAddMolesAtTemperature(coord, AtmosConstants.Oxygen, o2, _temperatureK);
            if (plasma > 0f)
                simulation.TryAddMolesAtTemperature(coord, AtmosConstants.Plasma, plasma, _temperatureK);

            SyncGasMetadata();
            return o2 + plasma;
        }

        private void SyncGasMetadata()
        {
            if (!CanWrite())
                return;

            float fill = _burst.Value || _capacity <= 0f ? 0f : Mathf.Clamp01(_contents.TotalMoles / _capacity);
            if (!Mathf.Approximately(_fill.Value, fill))
                _fill.Value = fill;

            byte dominant = _contents.TotalMoles <= 0.0001f
                ? GasCanister.NoGas
                : _contents.PlasmaMoles > _contents.OxygenMoles
                    ? (byte)AtmosConstants.Plasma.Value
                    : (byte)AtmosConstants.Oxygen.Value;
            if (_gas.Value != dominant)
                _gas.Value = dominant;

            SyncPressure();
        }

        private void SyncPressure()
        {
            if (!CanWrite())
                return;

            float pressure = _burst.Value ? 0f : CurrentPressureKpa();
            if (Mathf.Abs(pressure - _pressureKpa.Value) >= 1f || (pressure <= 0f && _pressureKpa.Value > 0f))
                _pressureKpa.Value = pressure;
        }

        private void SetLeakFlow(float molesPerSecond)
        {
            byte level = molesPerSecond <= 0.005f
                ? (byte)0
                : (byte)Mathf.Clamp(
                    Mathf.CeilToInt(Mathf.Sqrt(molesPerSecond / HandheldTankRules.FullJetMolesPerSecond) * 255f),
                    1, 255);

            if (_leakFlow.Value != level)
                _leakFlow.Value = level;

            SyncPressure();
        }

        private bool TryResolveCoord(out TileCoord coord)
        {
            coord = default;
            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.QueryService == null || tiles.CurrentMap == null)
                return false;

            coord = tiles.QueryService.WorldToTile(ResolveWorldPosition(), tiles.CurrentMap.MapId);
            return true;
        }

        private bool CanWrite() => NetworkObject == null || !NetworkObject.IsSpawned || IsServerInitialized;
    }
}
