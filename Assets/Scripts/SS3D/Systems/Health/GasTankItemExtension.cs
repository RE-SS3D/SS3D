using System;
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Audio;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// A finite gas supply for internals and oxygen treatment (Documents/design/armor.md §3), which leaks, warms and
    /// bursts (/tg/ <c>tanks.dm</c>). The server owns the moles, temperature and holes; clients see fill, pressure, leak
    /// level and holes. It leaks onto its carrier's tile while held, equipped or dropped, and loose its holes send it flying.
    /// A ledger holder (2026-12_matter-model.md, Decision 73): a breath, a leak, a burst and every joule it warms by go
    /// through the exchange ledger. Nothing fills a tank yet: its gas leaves, or burns in it to carbon dioxide (Decision 101).
    /// </summary>
    [MatterReservoir]
    public class GasTankItemExtension : NetworkBehaviour, IExamineContentProvider, IAtmosTurfDevice,
        IGasLeakVfxSource, IAmbientLoopState, IMatterHolder, IPunctureJet
    {
        private const float BurstVolume = 0.85f;
        private const float BurstMinRange = 1.5f;
        private const float BurstMaxRange = 20f;
        private const float AmbientDeadbandK = 5f;

        [SerializeField] private GasTankMix _contents;

        [SerializeField]
        [Tooltip("Nominal internal gas volume in SS3D tile units (2.5 = 1 tile). Tuned so spawn moles match /tg/ pressures.")]
        private float _volume = HandheldTankRules.OxygenTankVolume;

        private readonly SyncVar<float> _fill = new(1f);
        private readonly SyncVar<float> _pressureKpa = new();
        private readonly SyncVar<byte> _leakFlow = new();
        private readonly SyncVar<bool> _burst = new();
        private readonly SyncVar<byte> _gas = new(GasCanister.NoGas);
        private readonly SyncVar<bool> _dented = new();
        private readonly SyncList<CanisterHole> _holes = new();

        private MatterLedger _ledger;
        private float _capacity;
        private float _casingIntegrity = 1f;
        private bool _initialized;
        private bool _registered;
        private bool _dumpPending;
        private Item _item;
        private Rigidbody _body;
        private float _roomKpa;

        /// <summary>Server: raised when internal overpressure or ambient heat damages the tank casing.</summary>
        public event Action<float> OnServerStressDamage;

        /// <summary>Server: raised when internal pressure exceeds <see cref="HandheldTankRules.FragmentPressureKpa"/>.</summary>
        public event Action<float, float> OnServerOverpressureRupture;

        public event Action OnLeakChanged;

        public float Fill => _fill.Value;

        public bool IsEmpty => _burst.Value || _fill.Value <= 0f;

        /// <summary>Current mix. Server only: clients keep the prefab's starting values.</summary>
        public GasTankMix Contents => _contents;

        /// <summary>Synced internal gas pressure in kPa.</summary>
        public float PressureKpa => _pressureKpa.Value;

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

        public int LedgerSlot { get; set; } = -1;

        /// <summary>Server: the tank's site on the server's ledger, registered on first use; none without a ledger.</summary>
        public MatterSite ServerSite =>
            SubSystems.TryGet(out SubstancesSubSystem substances) ? SiteOn(substances.Ledger) : SiteOn(_ledger);

        public Rigidbody JetBody => _body;

        public float JetKilograms => _item != null ? _item.Weight : 1f;

        /// <summary>Server: pressure inside over the room's as of the last atmos tick, for the thrust.</summary>
        public float GaugeKpa => _burst.Value ? 0f : Mathf.Max(0f, CurrentPressureKpa() - _roomKpa);

        private void Awake()
        {
            _item = GetComponent<Item>();
            _body = GetComponent<Rigidbody>();
            _leakFlow.OnChange += (_, _, _) => OnLeakChanged?.Invoke();
            _burst.OnChange += (_, _, _) => OnLeakChanged?.Invoke();
            _holes.OnChange += (_, _, _, _, _) => OnLeakChanged?.Invoke();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            OnLeakChanged?.Invoke();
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
                atmos.PunctureJets.Remove(this);
            }

            _registered = false;
            SiteOn(null);
            base.OnStopServer();
        }

        /// <summary>Server / EditMode: initializes capacity, dominant gas, and synced pressure.</summary>
        public void ServerInitialize()
        {
            if (_initialized)
                return;

            _initialized = true;
            _capacity = _contents.TotalMoles;
            if (_volume <= 0f)
                _volume = HandheldTankRules.OxygenTankVolume;

            SyncGasMetadata();
        }

        /// <summary>
        /// Server / EditMode: draws <paramref name="moles"/> evenly across the tank's gases to <paramref name="to"/> (a breath
        /// and oxygen treatment to metabolism) through the ledger.
        /// </summary>
        public void ServerDraw(float moles, MatterAccount to = MatterAccount.Metabolism)
        {
            if (!CanWrite() || _burst.Value || moles <= 0f)
                return;

            ServerInitialize();
            MoveGas(ServerSite, MatterSite.External(to), moles);
        }

        /// <summary>
        /// Server: lets <paramref name="moles"/> of the tank's gas out into the air of the tile it is on (a jetpack's burn), or
        /// to space off the grid. Returns the moles that left the tank.
        /// </summary>
        public float ServerVent(float moles)
        {
            if (!CanWrite() || _burst.Value || moles <= 0f)
                return 0f;

            ServerInitialize();
            if (TryResolveCoord(out TileCoord coord)
                && SubSystems.TryGet(out AtmosSubSystem atmos)
                && atmos.LedgerSite is { } cells
                && cells.Simulation != null
                && cells.TryGetSite(coord, out _))
                return Release(cells, coord, moles);

            return MoveGas(ServerSite, MatterSite.External(MatterAccount.Space), moles);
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

            if (_registered && SubSystems.TryGet(out AtmosSubSystem atmos))
                atmos.PunctureJets.Add(this);
        }

        /// <summary>Server: a flame, blast or spark on this tank's tile warms its gas, from the fire account.</summary>
        public void ServerExposeHeat(float sourceTemperatureK)
        {
            if (_burst.Value || !CanWrite())
                return;

            ServerInitialize();
            MatterSite tank = ServerSite;
            if (tank.IsNone || !TryGetHeat(out float kelvin, out float capacity))
                return;

            float next = HandheldTankRules.ApplyHeatSpike(kelvin, sourceTemperatureK);
            if (_ledger.HeatNow(MatterSite.External(MatterAccount.Fire), tank, (next - kelvin) * capacity) > 0f)
                SyncPressure();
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

        /// <summary>Server: ruptures the tank once; its gas goes to its tile on the next atmos tick, never in the middle of the hit.</summary>
        public bool ServerBurst(out float releasedMoles, out float burstPressureKpa)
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
            _dumpPending = releasedMoles > 0f;

            if (NetworkObject != null && NetworkObject.IsSpawned && SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, CanisterAudioTrackIds.Burst, ResolveWorldPosition() + Vector3.up * 0.2f,
                    null, false, BurstVolume, UnityEngine.Random.Range(0.95f, 1.12f), BurstMinRange, BurstMaxRange);
            }

            return true;
        }

        /// <summary>Atmos tick (5 Hz) on the server: trades heat with the air, checks overpressure, and leaks gas into its tile.</summary>
        public void ServerTick(AtmosLedgerSite cells, float deltaTime)
        {
            // A burst tank that has let its gas go is done.
            if (_burst.Value && !_dumpPending)
                return;

            if (cells?.Simulation != null && TryResolveCoord(out TileCoord coord))
                ServerTickAt(cells, VesselAir.TileFor(cells.Simulation, coord, ResolveWorldPosition()), deltaTime);
        }

        /// <summary>One tick over <paramref name="coord"/>. Returns the moles that went into the cell.</summary>
        public float ServerTickAt(AtmosLedgerSite cells, TileCoord coord, float deltaTime)
        {
            if (cells?.Simulation == null || deltaTime <= 0f || !CanWrite())
                return 0f;

            ServerInitialize();
            AtmosSimulation air = cells.Simulation;
            bool overCell = air.TryGetCellTemperature(coord, out float roomTempK) && cells.TryGetSite(coord, out _);
            if (_burst.Value)
            {
                if (!_dumpPending)
                    return 0f;

                // Off the map the rest is lost to space.
                _dumpPending = false;
                if (overCell)
                    return Release(cells, coord, _contents.TotalMoles);

                MoveGas(SiteOn(cells.Ledger), MatterSite.External(MatterAccount.Space), _contents.TotalMoles);
                return 0f;
            }

            float pressure = CurrentPressureKpa();
            _roomKpa = air.GetCellPressure(coord);
            if (!overCell)
            {
                LeakToSpace(cells, pressure, deltaTime);
                return 0f;
            }

            // An intact tank at its room's temperature does nothing.
            if (_holes.Count == 0
                && _casingIntegrity >= HandheldTankRules.LeakIntegrityThreshold
                && pressure < HandheldTankRules.LeakPressureKpa
                && roomTempK < HandheldTankRules.ThermalDamageStartK
                && Mathf.Abs(roomTempK - _contents.Temperature) < AmbientDeadbandK)
            {
                if (_leakFlow.Value != 0)
                    _leakFlow.Value = 0;

                return 0f;
            }

            AtmosHolderHeat.Trade(cells, SiteOn(cells.Ledger), coord, HandheldTankRules.ThermalConductionRate, deltaTime);
            pressure = CurrentPressureKpa();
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
            float released = Release(cells, coord, HandheldTankRules.ComputeLeakMoles(
                _contents.TotalMoles, pressure, _roomKpa, _contents.Temperature, leakRate, deltaTime));
            SetLeakFlow(released / deltaTime);
            return released;
        }

        public float Available(ushort reagent) =>
            reagent == ReagentRegistry.None ? 0f
            : reagent == CoreReagents.Oxygen ? _contents.OxygenMoles
            : reagent == CoreReagents.Plasma ? _contents.PlasmaMoles
            : reagent == CoreReagents.CarbonDioxide ? _contents.CarbonDioxideMoles
            : 0f;

        public bool Accepts(ushort reagent) => false;

        public float Take(ushort reagent, float moles)
        {
            float taken = Mathf.Min(Mathf.Max(0f, moles), Available(reagent));
            if (taken <= 0f)
            {
                return 0f;
            }

            AddMoles(reagent, -taken);
            return HeatOf(reagent, taken, _contents.Temperature);
        }

        public void Put(ushort reagent, float moles, float joules)
        {
            // Accepts refuses every transfer: only what a reaction in the tank makes comes this way.
            TryGetHeat(out float kelvin, out float capacity);
            AddMoles(reagent, moles);
            if (TryGetHeat(out _, out float after))
            {
                _contents.Kelvin = (kelvin * capacity + joules) / after;
            }
        }

        public float HeatOf(ushort reagent, float moles, float kelvin)
        {
            ReagentDefinition definition = SubstancesSubSystem.CurrentRegistry?.Get(reagent);
            return definition != null ? moles * definition.GasHeatCapacity * kelvin : 0f;
        }

        public bool TryGetHeat(out float kelvin, out float capacity)
        {
            kelvin = _contents.Temperature;
            capacity = HeatOf(CoreReagents.Oxygen, _contents.OxygenMoles, 1f) + HeatOf(CoreReagents.Plasma, _contents.PlasmaMoles, 1f)
                + HeatOf(CoreReagents.CarbonDioxide, _contents.CarbonDioxideMoles, 1f);
            return capacity > 0f;
        }

        public void AddHeat(float joules)
        {
            if (TryGetHeat(out float kelvin, out float capacity))
            {
                _contents.Kelvin = kelvin + joules / capacity;
            }
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (_burst.Value)
            {
                sections.Add(new ExamineSection(ExamineText.Get(ExamineTankKeys.Burst, ExamineTankKeys.BurstFallback)));
                return;
            }

            // Level is fine print (examine.md §2/§7); below a quarter it reads as low.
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
            HandheldTankRules.ComputePressureKpa(_contents.TotalMoles, _contents.Temperature, _volume);

        // The tank's site on a ledger, moving it off the one it was on; null takes it off.
        private MatterSite SiteOn(MatterLedger ledger)
        {
            if (!ReferenceEquals(_ledger, ledger))
            {
                _ledger?.Holders(MatterSiteKind.Tank).Unregister(this);
                _ledger = ledger;
            }

            return ledger != null ? MatterSite.Tank(ledger.Holders(MatterSiteKind.Tank).Register(this)) : default;
        }

        private float Release(AtmosLedgerSite cells, TileCoord coord, float moles)
        {
            if (moles <= 0f || !cells.TryGetSite(coord, out MatterSite cell))
                return 0f;

            float released = MoveGas(SiteOn(cells.Ledger), cell, moles);
            if (released > 0f)
                cells.Simulation.ActivateRegion(coord, 1);

            return released;
        }

        // Past the grid there is no air to leak into, but a holed tank empties all the same.
        private void LeakToSpace(AtmosLedgerSite cells, float pressure, float deltaTime)
        {
            float rate = HandheldTankRules.ComputeLeakRate(_casingIntegrity, _holes.Count, pressure);
            float moles = HandheldTankRules.ComputeLeakMoles(_contents.TotalMoles, pressure, 0f, _contents.Temperature, rate, deltaTime);
            SetLeakFlow(MoveGas(SiteOn(cells.Ledger), MatterSite.External(MatterAccount.Space), moles) / deltaTime);
        }

        // Moves moles of the mix, each gas by its share, from the tank to a site.
        private float MoveGas(MatterSite tank, MatterSite to, float moles)
        {
            float total = _contents.TotalMoles;
            if (tank.IsNone || moles <= 0f || total <= 0f)
                return 0f;

            float share = Mathf.Min(moles, total) / total;
            float moved = _ledger.TransferNow(tank, to, CoreReagents.Oxygen, _contents.OxygenMoles * share)
                + _ledger.TransferNow(tank, to, CoreReagents.Plasma, _contents.PlasmaMoles * share)
                + _ledger.TransferNow(tank, to, CoreReagents.CarbonDioxide, _contents.CarbonDioxideMoles * share);
            SyncGasMetadata();
            return moved;
        }

        private void AddMoles(ushort reagent, float moles)
        {
            if (reagent == CoreReagents.Oxygen)
            {
                _contents.OxygenMoles += moles;
            }
            else if (reagent == CoreReagents.Plasma)
            {
                _contents.PlasmaMoles += moles;
            }
            else if (reagent == CoreReagents.CarbonDioxide)
            {
                _contents.CarbonDioxideMoles += moles;
            }
        }

        private byte DominantGas()
        {
            if (_contents.CarbonDioxideMoles > Mathf.Max(_contents.OxygenMoles, _contents.PlasmaMoles))
            {
                return (byte)AtmosConstants.CarbonDioxide.Value;
            }

            return (byte)(_contents.PlasmaMoles > _contents.OxygenMoles ? AtmosConstants.Plasma.Value : AtmosConstants.Oxygen.Value);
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
                : DominantGas();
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

            // A burn changes the mix between ticks, not only the pressure.
            SyncGasMetadata();
        }

        private bool TryResolveCoord(out TileCoord coord)
        {
            coord = default;
            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.QueryService == null || tiles.CurrentMap == null)
                return false;

            coord = tiles.QueryService.WorldToTile(ResolveWorldPosition());
            return true;
        }

        private bool CanWrite() => NetworkObject == null || !NetworkObject.IsSpawned || IsServerInitialized;
    }
}
