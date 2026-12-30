using System;
using System.Collections;
using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Audio;
using SS3D.Systems.Examine;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Atmospherics.Canisters
{
    /// <summary>
    /// A portable gas canister or large gas tank (gas-canisters.plan.md, /tg/ <c>canister.dm</c>). The server owns its
    /// gas; each atmos tick an open valve releases into the tile up to the release pressure, and a damaged casing leaks
    /// as /tg/'s <c>gas_leaker</c> does, out of the holes rounds punched in it. Its gas warms with the room, and too much
    /// pressure or a hot fire wears the casing (<see cref="CanisterStress"/>), creaking. When its casing
    /// breaks the canister bursts and dumps the rest. Clients see the pressure, the flows and the holes, never the moles.
    /// </summary>
    [RequireComponent(typeof(PlacedTileObject))]
    public sealed class GasCanister : InteractionTargetNetworkBehaviour, IAtmosTurfDevice, IGasLeakVfxSource,
        IToggleable, IAmbientLoopState, IExamineContentProvider, IEditableSetup
    {
        /// <summary>A flow this strong (moles per second) draws the jet at full size.</summary>
        public const float FullJetMolesPerSecond = 120f;

        public const byte NoGas = byte.MaxValue;

        private const float BurstVolume = 1f;
        private const float BurstMinRange = 2f;
        private const float BurstMaxRange = 25f;
        private const float PopVolume = 0.8f;
        private const float GroanVolume = 0.7f;
        private const float GroanSeconds = 6f;
        private const float WarningGroanSeconds = 10f;
        private const float StrainMinRange = 1.5f;
        private const float StrainMaxRange = 18f;

        [SerializeField]
        [Tooltip("Gas volume; 2.5 is one tile. /tg/ canister 2000 L = 2, large tank 2500 L = 2.5.")]
        private float _volume = 2f;

        [SerializeField]
        [Tooltip("Pressure it spawns at, 20 °C. /tg/ canister: 90 atm × filled 0.5.")]
        private float _fillPressureKpa = CanisterRelease.AtmosphereKpa * 45f;

        [SerializeField]
        [Tooltip("Shares of oxygen, nitrogen, CO₂ and plasma (AtmosConstants gas ids 0-3); all zero spawns it empty.")]
        private float[] _fillShares = new float[AtmosConstants.DefaultGasCount];

        [SerializeField]
        [Tooltip("/tg/ gas_leaker leak_rate: canister 0.01, large tank 0.05.")]
        private float _leakRate = CanisterRelease.CanisterLeakRate;

        [SerializeField]
        [Tooltip("/tg/ integrity_failure, where it bursts: canister 0.4, large tank 0.2.")]
        private float _failureIntegrity = CanisterRelease.CanisterFailureIntegrity;

        [SerializeField]
        [Tooltip("Pressure a whole casing holds without wear (CanisterStress); damage lowers it.")]
        private float _pressureLimitKpa = CanisterStress.CanisterLimitKpa;

        [SerializeField]
        [Tooltip("Where the valve releases, pointing out along its blue axis.")]
        private Transform _valveNozzle;

        [SerializeField]
        private Sprite _valveOpenIcon;

        [SerializeField]
        private Sprite _valveClosedIcon;

        private readonly SyncVar<bool> _valveOpen = new();

        private readonly SyncVar<float> _releaseKpa = new(CanisterRelease.DefaultReleaseKpa);

        private readonly SyncVar<float> _pressureKpa = new();

        private readonly SyncVar<byte> _valveFlow = new();

        private readonly SyncVar<byte> _leakFlow = new();

        private readonly SyncVar<bool> _burst = new();

        private readonly SyncVar<byte> _gas = new(NoGas);

        /// <summary>Below the dented fraction, for the examine line; the casing's own integrity stays server-side.</summary>
        private readonly SyncVar<bool> _dented = new();

        /// <summary>Over its limit, for the examine line.</summary>
        private readonly SyncVar<CasingStrain> _strain = new();

        private float _casingIntegrity = 1f;
        private float _nextPop;
        private float _nextGroan;
        private Coroutine _blinking;

        private readonly SyncList<CanisterHole> _holes = new();

        private CanisterContents _contents;
        private PlacedTileObject _tileObject;
        private bool _registered;
        private bool _dumpPending;

        /// <summary>Server: pressure or fire wore away this share (0–1) of the whole casing; <c>CanisterDamageLink</c> applies it.</summary>
        public event Action<float> OnServerStress;

        /// <summary>
        /// Server: each atmos tick while it is holed, the velocity its jets slide it at (<see cref="PunctureThrust.SlideVelocity"/>);
        /// <c>CanisterDamageLink</c> moves it.
        /// </summary>
        public event Action<Vector3> OnServerJet;

        /// <summary>Server: the casing burst.</summary>
        public event Action OnServerBurst;

        public event Action OnLeakChanged;

        public bool IsValveOpen => _valveOpen.Value;

        public float ReleasePressureKpa => _releaseKpa.Value;

        /// <summary>Synced tank pressure.</summary>
        public float PressureKpa => _pressureKpa.Value;

        /// <summary>0–1: how hard the valve is releasing right now.</summary>
        public float ValveFlow => _valveFlow.Value / 255f;

        /// <summary>0–1: how hard the holes are leaking right now.</summary>
        public float LeakFlow => _leakFlow.Value / 255f;

        public bool IsBurst => _burst.Value;

        /// <summary>Synced: the gas inside is over what the casing can hold.</summary>
        public bool IsStraining => _strain.Value == CasingStrain.Over;

        /// <summary>It groans near its pressure limit, and nothing wears yet.</summary>
        public bool IsNearLimit => _strain.Value == CasingStrain.Near;

        /// <summary>Server: the pressure the casing can hold now, less the more it's worn.</summary>
        public float ServerLimitKpa => CanisterStress.LimitKpa(_pressureLimitKpa, _casingIntegrity);

        /// <summary>The gas it holds most of (an <see cref="AtmosConstants"/> gas id), or <see cref="NoGas"/>.</summary>
        public byte Gas => _gas.Value;

        public IReadOnlyList<CanisterHole> Holes => _holes;

        public Transform ValveNozzle => _valveNozzle != null ? _valveNozzle : transform;

        public float JetScale => 1f;

        public Vector3 BurstOffset => Vector3.up * 0.5f;

        public bool IsLoopRunning => !_burst.Value && (_valveFlow.Value > 0 || _leakFlow.Value > 0);

        /// <summary>Server only: the gas inside, for the panel's breakdown and tests.</summary>
        public CanisterContents Contents => _contents;

        /// <summary>Server: the pressure of the tile it stands on, as of the last atmos tick.</summary>
        public float ServerRoomPressureKpa { get; private set; }


        /// <summary>The tile it stands on now: a dragged canister stays registered on the tile it was placed on.</summary>
        private TileCoord Coord
        {
            get
            {
                if (_tileObject == null)
                    TryGetComponent(out _tileObject);

                return _tileObject != null ? TileMaps.TileUnder(transform.position) : default;
            }
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _valveFlow.OnChange += (_, _, _) => OnLeakChanged?.Invoke();
            _leakFlow.OnChange += (_, _, _) => OnLeakChanged?.Invoke();
            _burst.OnChange += (_, _, _) => OnLeakChanged?.Invoke();
            _holes.OnChange += (_, _, _, _, _) => OnLeakChanged?.Invoke();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            ServerInitialize();
            if (SubSystems.TryGet(out AtmosSubSystem atmos))
            {
                atmos.RegisterTurfDevice(this);
                _registered = true;
            }
        }

        public override void OnStopServer()
        {
            // FishNet clears IsServer before OnDestroy (machine-interface pitfall): unregister here.
            if (_registered && SubSystems.TryGet(out AtmosSubSystem atmos))
            {
                // A blast can take the wreck off the map before the atmos tick its burst dumps on.
                if (_dumpPending && atmos.LedgerSite?.Simulation != null)
                    DumpBurst(atmos.LedgerSite, Coord);

                atmos.UnregisterTurfDevice(this);
            }

            _contents?.Leave();
            _registered = false;

            base.OnStopServer();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            _pressureKpa.OnChange += HandlePressureChanged;
            _strain.OnChange += HandleStrainChanged;
            RefreshLamps();
            OnLeakChanged?.Invoke();
        }

        public override void OnStopClient()
        {
            _pressureKpa.OnChange -= HandlePressureChanged;
            _strain.OnChange -= HandleStrainChanged;
            StopBlinking();
            base.OnStopClient();
        }

        private void HandlePressureChanged(float before, float now, bool asServer)
        {
            if (_blinking == null && CanisterLevelLamps.LevelOf(before) != CanisterLevelLamps.LevelOf(now))
                CanisterLevelLamps.Show(gameObject, CanisterLevelLamps.LevelOf(now));
        }

        private void HandleStrainChanged(CasingStrain before, CasingStrain now, bool asServer) => RefreshLamps();

        private void RefreshLamps()
        {
            if (_strain.Value == CasingStrain.None)
            {
                StopBlinking();
                CanisterLevelLamps.Show(gameObject, CanisterLevelLamps.LevelOf(_pressureKpa.Value));
            }
            else if (_blinking == null)
            {
                _blinking = StartCoroutine(Blink());
            }
        }

        private void StopBlinking()
        {
            if (_blinking != null)
                StopCoroutine(_blinking);

            _blinking = null;
        }

        private IEnumerator Blink()
        {
            var wait = new WaitForSeconds(CanisterLevelLamps.BlinkSeconds);
            for (bool lit = true; ; lit = !lit)
            {
                CanisterLevelLamps.Show(gameObject, lit ? CanisterLevelLamps.Level.Full : CanisterLevelLamps.Level.Empty);
                yield return wait;
            }
        }

        /// <summary>Server / EditMode: fill from the prefab. Safe to call twice.</summary>
        public void ServerInitialize()
        {
            if (_contents != null)
                return;

            _contents = new CanisterContents(_volume);
            _contents.Fill(_fillPressureKpa, _fillShares);
            int gas = _contents.DominantGas();
            _gas.Value = gas < 0 ? NoGas : (byte)gas;
            _pressureKpa.Value = _contents.PressureKpa;
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            if (_burst.Value)
                return Array.Empty<IInteraction>();

            return new IInteraction[]
            {
                new ToggleInteraction
                {
                    OnName = "Close valve",
                    OffName = "Open valve",
                    IconOn = _valveOpenIcon,
                    IconOff = _valveClosedIcon,
                },
            };
        }

        public bool GetState() => _valveOpen.Value;

        public void Toggle()
        {
            if (!CanWrite())
                return;

            ServerSetValveOpen(!_valveOpen.Value);
        }

        public void ServerSetValveOpen(bool open)
        {
            if (!CanWrite() || (open && _burst.Value))
                return;

            _valveOpen.Value = open;
            if (!open)
                _valveFlow.Value = 0;

        }

        public void ServerSetReleasePressure(float kpa)
        {
            if (!CanWrite())
                return;

            _releaseKpa.Value = CanisterRelease.ClampReleaseKpa(kpa);
        }

        /// <summary>Server: vents through the valve, holes or a burst into the tile it stands on, through the ledger.</summary>
        public void ServerTick(AtmosLedgerSite cells, float deltaTime)
        {
            AtmosSimulation turfSimulation = cells?.Simulation;
            if (_contents == null || turfSimulation == null || deltaTime <= 0f)
                return;

            TileCoord coord = VesselAir.TileFor(turfSimulation, Coord, transform.position);
            bool onGrid = turfSimulation.TryGetCellTemperature(coord, out float airKelvin);
            // Off the grid only a hole or a burst lets gas go, into space: the valve waits, for a map's cells may still be loading.
            if (!onGrid && !_dumpPending && (_burst.Value || _holes.Count == 0))
                return;

            ServerRoomPressureKpa = turfSimulation.GetCellPressure(coord);

            if (_burst.Value)
            {
                // The burst dumps on the atmos tick, never in the middle of the hit that caused it.
                if (_dumpPending)
                    DumpBurst(cells, coord);

                return;
            }

            if (onGrid)
            {
                TradeHeat(cells, coord, airKelvin, deltaTime);
                Strain(airKelvin, deltaTime);
                if (_burst.Value)
                    return;
            }

            float valveMoles = 0f;
            if (_valveOpen.Value && onGrid)
            {
                float moles = CanisterRelease.ReleaseMoles(_contents.PressureKpa, turfSimulation.GetCellPressure(coord),
                    _releaseKpa.Value, AtmosConstants.CellVolume, _contents.Temperature, 1f, deltaTime);
                valveMoles = Release(cells, coord, moles);
            }

            float leakMoles = 0f;
            float rate = CanisterRelease.LeakRate(_casingIntegrity,
                _failureIntegrity, _leakRate, _holes.Count);
            if (rate > 0f)
            {
                float pressure = _contents.PressureKpa;
                float moles = CanisterRelease.ReleaseMoles(pressure, turfSimulation.GetCellPressure(coord), pressure,
                    AtmosConstants.CellVolume, _contents.Temperature, rate, deltaTime);
                leakMoles = Release(cells, coord, moles);
            }

            SetFlows(valveMoles / deltaTime, leakMoles / deltaTime);
            if (_holes.Count > 0)
                OnServerJet?.Invoke(PunctureThrust.SlideVelocity(_holes, transform, _contents.PressureKpa - ServerRoomPressureKpa));
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (_burst.Value)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineCanisterKeys.Burst, ExamineCanisterKeys.BurstFallback)));
                return;
            }

            int gaugeKpa = Mathf.RoundToInt(_pressureKpa.Value);
            sections.Add(new ExamineSection(ExamineText.GetAmount(ExamineCanisterKeys.Gauge, ExamineCanisterKeys.GaugeFallback,
                gaugeKpa <= 0, gaugeKpa), ExamineBand.Close));
            if (_valveOpen.Value)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineCanisterKeys.ValveOpen,
                    ExamineCanisterKeys.ValveOpenFallback, Mathf.RoundToInt(_releaseKpa.Value))));
            }

            if (IsStraining)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineCanisterKeys.Straining, ExamineCanisterKeys.StrainingFallback)));
            }
            else if (IsNearLimit)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineCanisterKeys.NearLimit, ExamineCanisterKeys.NearLimitFallback)));
            }

            if (_leakFlow.Value > 0)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineCanisterKeys.Leaking, ExamineCanisterKeys.LeakingFallback)));
            }
            else if (_dented.Value)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineCanisterKeys.Dented, ExamineCanisterKeys.DentedFallback)));
            }
        }

        [Serializable]
        private class CanisterSetup
        {
            [SetupField("Valve open")]
            public bool valveOpen;

            [SetupField("Release pressure", Min = CanisterRelease.MinReleaseKpa, Max = CanisterRelease.MaxReleaseKpa,
                Step = CanisterRelease.ReleaseStepKpa, Unit = "kPa")]
            public float releaseKpa = CanisterRelease.DefaultReleaseKpa;
        }

        public string SetupTitle => "Canister";

        public object DescribeSetup() => new CanisterSetup { valveOpen = _valveOpen.Value, releaseKpa = _releaseKpa.Value };

        public bool ShowsSetupField(string field) => true;

        public void ApplyEditedSetup(object setup) => RestoreSetup(JsonUtility.ToJson(setup));

        public string SetupKey => "gas-canister";

        public string CaptureSetup()
        {
            string current = JsonUtility.ToJson(new CanisterSetup { valveOpen = _valveOpen.Value, releaseKpa = _releaseKpa.Value });
            return current == JsonUtility.ToJson(new CanisterSetup()) ? null : current;
        }

        public void RestoreSetup(string json)
        {
            CanisterSetup setup = new();
            if (!string.IsNullOrEmpty(json))
                JsonUtility.FromJsonOverwrite(json, setup);

            ServerSetReleasePressure(setup.releaseKpa);
            ServerSetValveOpen(setup.valveOpen);
        }

        // Each gas by its share of the contents, from the canister's ledger site to the cell's.
        private void DumpBurst(AtmosLedgerSite cells, TileCoord coord)
        {
            _dumpPending = false;
            Release(cells, coord, _contents.TotalMoles);
            cells.Simulation.ActivateRegion(coord, 1);
        }

        private float Release(AtmosLedgerSite cells, TileCoord coord, float moles)
        {
            float total = _contents.TotalMoles;
            float share = total > 0f ? Mathf.Min(Mathf.Max(0f, moles), total) / total : 0f;
            if (share <= 0f || !_contents.TryJoin(cells, out MatterSite canister))
                return 0f;

            if (!cells.TryGetSite(coord, out MatterSite cell))
                cell = MatterSite.External(MatterAccount.Space);

            float taken = 0f;
            for (int gas = 0; gas < _contents.Moles.Length; gas++)
            {
                ushort reagent = cells.ReagentOf(gas);
                if (_contents.Moles[gas] > 0f && reagent != ReagentRegistry.None)
                    taken += cells.Ledger.TransferNow(canister, cell, reagent, _contents.Moles[gas] * share);
            }

            return taken;
        }

        // On a port the line's gas sets the temperature, and an empty canister has none.
        private void TradeHeat(AtmosLedgerSite cells, TileCoord coord, float airKelvin, float deltaTime)
        {
            if (_contents.Pooled || Mathf.Abs(airKelvin - _contents.Temperature) < CanisterStress.SleepKelvin
                || !_contents.TryJoin(cells, out MatterSite canister))
            {
                return;
            }

            AtmosHolderHeat.Trade(cells, canister, coord, CanisterStress.ConductionRate, deltaTime);
        }

        // Groans near its limit; over it, or in a fire, the casing wears as well.
        private void Strain(float airKelvin, float deltaTime)
        {
            float pressure = _contents.PressureKpa;
            float limit = ServerLimitKpa;
            CasingStrain strain = CanisterStress.StrainAt(pressure, limit);
            if (_strain.Value != strain)
                _strain.Value = strain;

            // They run down while it holds too, so one hovering at its limit doesn't rattle.
            _nextPop -= deltaTime;
            _nextGroan -= deltaTime;
            float wear = CanisterStress.WearPerSecond(pressure, limit, airKelvin);
            if (wear <= 0f)
            {
                if (strain == CasingStrain.Near)
                    PlayGroan(WarningGroanSeconds);

                return;
            }

            PlayStrain();
            OnServerStress?.Invoke(wear * deltaTime);
        }

        private void PlayGroan(float everySeconds)
        {
            if (_nextGroan > 0f)
                return;

            _nextGroan = everySeconds;
            PlaySound(CanisterAudioTrackIds.Groans, GroanVolume, StrainMinRange, StrainMaxRange);
        }

        // Pops quicken with the wear; a groan runs under them.
        private void PlayStrain()
        {
            PlayGroan(GroanSeconds);
            if (_nextPop <= 0f)
            {
                _nextPop = CanisterStress.CreakSeconds(_casingIntegrity);
                PlaySound(CanisterAudioTrackIds.Pops, PopVolume, StrainMinRange, StrainMaxRange);
            }
        }

        private void PlaySound(string[] clips, float volume, float minRange, float maxRange)
        {
            if (NetworkObject == null || !NetworkObject.IsSpawned || !SubSystems.TryGet(out AudioSubSystem audio))
                return;

            audio.PlayAudioSource(AudioType.Sfx, clips[UnityEngine.Random.Range(0, clips.Length)], transform.position + Vector3.up * 0.6f,
                null, false, volume, UnityEngine.Random.Range(0.92f, 1.08f), minRange, maxRange);
        }

        private void SetFlows(float valveMolesPerSecond, float leakMolesPerSecond)
        {
            byte valve = ToLevel(valveMolesPerSecond);
            byte leak = ToLevel(leakMolesPerSecond);
            float pressure = _contents.PressureKpa;
            bool changed = valve != _valveFlow.Value || leak != _leakFlow.Value
                || Mathf.Abs(pressure - _pressureKpa.Value) >= 0.5f;
            if (!changed)
                return;

            _valveFlow.Value = valve;
            _leakFlow.Value = leak;
            _pressureKpa.Value = pressure;
        }

        /// <summary>Any flow at all shows at least a wisp; <see cref="FullJetMolesPerSecond"/> and up is full.</summary>
        internal static byte ToLevel(float molesPerSecond)
        {
            if (molesPerSecond <= 0.01f)
                return 0;

            return (byte)Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(molesPerSecond / FullJetMolesPerSecond) * 255f), 1, 255);
        }

        /// <summary>
        /// Server: the casing's integrity as a fraction of full, which /tg/'s leak formula reads. The damage side
        /// (<c>CanisterDamageLink</c>) pushes it after every hit and repair.
        /// </summary>
        public void ServerSetCasingIntegrity(float fraction, bool dented)
        {
            _casingIntegrity = Mathf.Clamp01(fraction);
            if (CanWrite() && _dented.Value != dented)
                _dented.Value = dented;
        }

        /// <summary>Server: a round, blade or shrapnel got through the casing here; gas leaks from it from now on.</summary>
        public void ServerPuncture(Vector3 worldPoint, Vector3 worldNormal)
        {
            if (_burst.Value || _holes.Count >= CanisterRelease.MaxHoles || !CanWrite())
                return;

            _holes.Add(new CanisterHole
            {
                LocalPoint = transform.InverseTransformPoint(worldPoint),
                LocalNormal = transform.InverseTransformDirection(worldNormal).normalized,
            });
        }

        /// <summary>Server: the casing failed. Ignored once burst.</summary>
        public void ServerBurst()
        {
            if (_burst.Value || !CanWrite())
                return;

            Burst();
        }

        /// <summary>/tg/ <c>canister_break()</c>: everything left goes to the tile at once, with a spray.</summary>
        private void Burst()
        {
            _burst.Value = true;
            _valveOpen.Value = false;
            _valveFlow.Value = 0;
            _leakFlow.Value = 0;
            _dumpPending = true;
            _pressureKpa.Value = 0f;
            _strain.Value = CasingStrain.None;
            PlaySound(new[] { CanisterAudioTrackIds.Burst }, BurstVolume, BurstMinRange, BurstMaxRange);
            OnServerBurst?.Invoke();
        }

        // Same guard as BreakableDevice: never write SyncVars on a pure client, but allow EditMode / unspawned.
        private bool CanWrite() => NetworkObject == null || !NetworkObject.IsSpawned || IsServerInitialized;
    }
}
