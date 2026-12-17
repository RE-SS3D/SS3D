using SS3D.Attributes;
﻿using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Logging;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// Networked liquid vessel. Mixture entries sync via <see cref="SyncList{T}"/>, each by its reagent's registry index;
    /// the prefab's <see cref="_initialMixture"/> names reagents by string id and is seeded on the server only. The server
    /// keeps its heat in joules (<see cref="ContainerHeat"/>) and syncs the temperature that follows from it; it trades heat
    /// with its cell's air on atmos's tick while it is more than a kelvin off, and sleeps otherwise.
    /// </summary>
    [MatterReservoir]
    public class SubstanceContainer : InteractionTargetNetworkBehaviour
    {
        public static event Action<SubstanceContainer, HazardKind, Vector3> HazardOccurred;

        [SerializeField]
        private List<AuthoredMixtureEntry> _initialMixture = new();

        [SerializeField]
        private float _defaultVolumeMl = 100f;

        [Tooltip("Pours into and out of other containers by hand: a mug, a bucket, a tank. Off for a mop, which holds liquid "
                 + "but is wetted and used its own way.")]
        [SerializeField]
        private bool _poursByHand = true;

        [Tooltip("A can: it starts sealed (locked), so nothing goes in or out and none of it spills until it is opened.")]
        [SerializeField]
        private bool _startsSealed;

        [Tooltip("Open to the air: at its boiling point what it holds boils off while it is loose or in a hand. A soda can and a "
                 + "fuel tank are sealed; sealed keeps the matter in, not the heat (2026-12_matter-model.md Decision 71).")]
        [SerializeField]
        private bool _isOpen = true;

        private readonly SyncVar<float> _capacityMl = new();

        private readonly SyncVar<float> _currentVolumeMl = new();

        private readonly SyncVar<float> _temperatureKelvin = new(SubstanceConstants.DefaultAmbientKelvin);

        private readonly SyncVar<bool> _locked = new();

        private readonly SyncVar<bool> _initialised = new();

        private readonly SyncList<MixtureEntry> _entries = new();
        private readonly List<MixtureEntry> _working = new();
        private ReadOnlyCollection<MixtureEntry> _workingView;
        private bool _heatRegistered;
        private bool _aboveFlashPoint;

        // Server: heat in joules, and the heat capacity in J/K of the contents and the vessel it is shared over.
        private float _heatJoules;
        private float _heatCapacity;

        // Server: the mix matched a recipe but for its temperature, so a heat step tries it again.
        private bool _awaitsTemperature;

        public float CapacityMl => _capacityMl.Value;
        public float CurrentVolumeMl => _currentVolumeMl.Value;
        public float RemainingVolumeMl => Mathf.Max(0f, _capacityMl.Value - _currentVolumeMl.Value);
        public float TemperatureKelvin => _temperatureKelvin.Value;
        public bool Locked => _locked.Value;
        public bool PoursByHand => _poursByHand;
        public bool IsOpen => _isOpen;
        public bool CanTransfer => !_locked.Value;
        public bool IsEmpty => _currentVolumeMl.Value <= SubstanceConstants.VolumeEpsilonMl;

        /// <summary>Server: the heat in joules it holds, contents and vessel.</summary>
        public float HeatJoules => _heatJoules;

        /// <summary>Server: J/K of the contents and the vessel together.</summary>
        public float HeatCapacity => _heatCapacity;

        /// <summary>Server: whether <see cref="SubstancesSubSystem"/> trades its heat on the matter tick.</summary>
        internal bool HeatAwake { get; set; }

        /// <summary>Server: its slot among the ledger's containers (<see cref="ContainerReservoirs"/>); -1 while unregistered.</summary>
        internal int LedgerSlot { get; set; } = -1;

        /// <summary>Server: its site in the exchange ledger.</summary>
        public MatterSite Site => MatterSite.Container(LedgerSlot);

        [MatterCopy("scratch: the shares MoveShare hands the ledger")]
        private readonly List<MixtureEntry> _moving = new();

        /// <summary>
        /// Live read of mixture. Prefer iterating once; do not call hot paths that allocate.
        /// </summary>
        public IReadOnlyList<MixtureEntry> Entries
        {
            get
            {
                SyncWorkingFromNetworked();
                return _workingView ??= _working.AsReadOnly();
            }
        }

        public event Action<SubstanceContainer> ContentsChanged;

        protected override void OnAwake()
        {
            base.OnAwake();
            _entries.OnChange += HandleEntriesChanged;
        }

        public override void OnStopNetwork()
        {
            _entries.OnChange -= HandleEntriesChanged;
            UnregisterHeat();
            base.OnStopNetwork();
        }

        /// <summary>
        /// Seed prefab <see cref="_initialMixture"/> on the server only.
        /// Writing SyncVars from Unity <c>Start</c> on pure clients hits the smoke denylist.
        /// </summary>
        [ReagentIdBoundary("the prefab's authored starting contents, read once at spawn")]
        public override void OnStartServer()
        {
            base.OnStartServer();

            if (!_initialised.Value)
            {
                if (_capacityMl.Value <= 0f)
                {
                    _capacityMl.Value = _defaultVolumeMl;
                }

                ResetHeat(SampleAirKelvin());
                if (_initialMixture != null)
                {
                    for (int i = 0; i < _initialMixture.Count; i++)
                    {
                        AuthoredMixtureEntry entry = _initialMixture[i];
                        if (string.IsNullOrEmpty(entry.ReagentId) || entry.VolumeMl <= 0f)
                        {
                            continue;
                        }

                        ushort reagent = IndexOf(entry.ReagentId);
                        if (reagent == ReagentRegistry.None)
                        {
                            Log.Error(this, $"{name} starts with '{entry.ReagentId}', which isn't in the reagent registry: it starts without it.");
                            continue;
                        }

                        Seed(reagent, entry.VolumeMl, SampleAirKelvin());
                    }
                }

                // After the filling, which a sealed container refuses.
                if (_startsSealed)
                {
                    _locked.Value = true;
                }

                _initialised.Value = true;
            }

            else
            {
                // A container that comes back keeps its synced temperature.
                RecalculateHeatCapacity();
                _heatJoules = _heatCapacity * _temperatureKelvin.Value;
            }

            RegisterHeat();
        }

        public override void OnStopServer()
        {
            UnregisterHeat();
            base.OnStopServer();
        }

        [Server]
        public void Init(float capacityMl, bool locked)
        {
            if (_initialised.Value)
            {
                Log.Warning(this, "already initialised, returning");
                return;
            }

            _capacityMl.Value = capacityMl;
            _locked.Value = locked;
            ResetHeat(SubstanceConstants.DefaultAmbientKelvin);
            _initialised.Value = true;
        }

        [Server]
        public void SetLocked(bool locked) => _locked.Value = locked;

        [Server]
        public void ChangeCapacity(float newCapacityMl)
        {
            _capacityMl.Value = Mathf.Max(0f, newCapacityMl);
            KeepTemperatureThroughChange();
        }

        /// <summary>
        /// Server: adds some of a reagent from <paramref name="from"/> (a sink's tap from supply, a body's waste from
        /// metabolism) through the exchange ledger, at <paramref name="kelvin"/> or the air's around it; its heat mixes in with
        /// what is there. Returns the mL it took: no more than its room.
        /// </summary>
        [Server]
        public float Add(MatterAccount from, ushort reagent, float volumeMl, float kelvin = float.NaN)
        {
            ReagentDefinition definition = Registry?.Get(reagent);
            MatterLedger ledger = Ledger;
            float room = Mathf.Min(volumeMl, RemainingVolumeMl);
            if (!CanTransfer || room <= 0f || definition == null || ledger == null || LedgerSlot < 0)
            {
                return 0f;
            }

            float moles = ledger.TransferNow(MatterSite.External(from), Site, reagent, definition.VolumeMlToMoles(room),
                float.IsNaN(kelvin) ? SampleAirKelvin() : kelvin);
            return definition.MolesToVolumeMl(moles);
        }

        /// <summary>Server: takes up to <paramref name="volumeMl"/> of a reagent out to <paramref name="to"/>, through the ledger. Returns the mL taken.</summary>
        [Server]
        public float Remove(MatterAccount to, ushort reagent, float volumeMl)
        {
            ReagentDefinition definition = Registry?.Get(reagent);
            MatterLedger ledger = Ledger;
            if (!CanTransfer || volumeMl <= 0f || definition == null || ledger == null || LedgerSlot < 0)
            {
                return 0f;
            }

            return definition.MolesToVolumeMl(ledger.TransferNow(Site, MatterSite.External(to), reagent, definition.VolumeMlToMoles(volumeMl)));
        }

        /// <summary>Server: pours <paramref name="volumeMl"/> of its mix, in its shares, into <paramref name="other"/> through the ledger.</summary>
        [Server]
        public void TransferVolume(SubstanceContainer other, float volumeMl)
        {
            MatterLedger ledger = Ledger;
            if (other == null || ledger == null || LedgerSlot < 0 || other.LedgerSlot < 0 || !CanTransfer || !other.CanTransfer
                || volumeMl <= 0f || IsEmpty)
            {
                return;
            }

            float transfer = Mathf.Min(volumeMl, CurrentVolumeMl, other.RemainingVolumeMl);
            if (transfer <= SubstanceConstants.VolumeEpsilonMl)
            {
                return;
            }

            MoveShare(ledger, other.Site, transfer / CurrentVolumeMl);
        }

        /// <summary>
        /// Server: <paramref name="volumeMl"/> of its mix, in its shares, into <paramref name="to"/> through the ledger (a drink
        /// into a stomach). It arrives at <paramref name="kelvin"/>; the difference in heat goes to <paramref name="remainder"/>.
        /// </summary>
        [Server]
        public void TransferVolume(MatterSite to, float volumeMl, float kelvin, MatterAccount remainder)
        {
            MatterLedger ledger = Ledger;
            if (ledger != null && LedgerSlot >= 0 && !to.IsNone && CanTransfer && !IsEmpty && volumeMl > 0f)
            {
                MoveShare(ledger, to, Mathf.Clamp01(volumeMl / CurrentVolumeMl), kelvin, remainder);
            }
        }

        /// <summary>Server: <paramref name="volumeMl"/> of its mix, in its shares, out to <paramref name="to"/> through the ledger (a spill into space).</summary>
        [Server]
        public void RemoveVolume(MatterAccount to, float volumeMl)
        {
            MatterLedger ledger = Ledger;
            if (ledger != null && LedgerSlot >= 0 && !IsEmpty && volumeMl > 0f)
            {
                MoveShare(ledger, MatterSite.External(to), Mathf.Clamp01(volumeMl / CurrentVolumeMl));
            }
        }

        /// <summary>Server: empties it to <paramref name="to"/> (a sink's drain to supply) through the ledger.</summary>
        [Server]
        public void Empty(MatterAccount to)
        {
            MatterLedger ledger = Ledger;
            if (ledger != null && LedgerSlot >= 0 && !IsEmpty)
            {
                MoveShare(ledger, MatterSite.External(to), 1f);
            }
        }

        // Moves a share of every reagent it holds to a site, each through the ledger.
        private void MoveShare(MatterLedger ledger, MatterSite to, float share, float kelvin = 0f,
            MatterAccount remainder = MatterAccount.Structure)
        {
            ReagentRegistry registry = Registry;
            SyncWorkingFromNetworked();
            _moving.Clear();
            _moving.AddRange(_working);
            for (int i = 0; i < _moving.Count; i++)
            {
                ReagentDefinition definition = registry?.Get(_moving[i].Reagent);
                if (definition != null)
                {
                    ledger.TransferNow(Site, to, _moving[i].Reagent, definition.VolumeMlToMoles(_moving[i].VolumeMl * share),
                        kelvin, remainder);
                }
            }

            _moving.Clear();
        }

        // Its authored starting contents (Decision 67: a reservoir's starting state isn't a move), at the air's temperature.
        private void Seed(ushort reagent, float volumeMl, float kelvin)
        {
            SyncWorkingFromNetworked();
            float accepted = MixtureOperations.Add(_working, reagent, volumeMl, RemainingVolumeMl);
            if (accepted > 0f)
            {
                PushWorkingToNetworked();
                RecalculateVolume();
                _heatJoules += ContainerHeat.HeatCapacityOf(Registry, reagent, accepted) * kelvin;
                RecalculateHeatCapacity();
                PublishTemperature();
                OnContentsChanged();
                ResolveReactionsAfterPour();
            }
        }

        /// <summary>Server: a pour's reactions, with its bad mixes (chemistry §4, §6).</summary>
        [Server]
        private void ResolveReactionsAfterPour() => ResolveReactions(raiseHazards: true);

        /// <summary>
        /// Server: reacts the mix at its temperature. A pour raises a near miss or a bad pair as a hazard; a heat step only
        /// sets off a recipe that was waiting on temperature, so a mix sitting a little off a recipe isn't a hazard every tick.
        /// </summary>
        [Server]
        private void ResolveReactions(bool raiseHazards)
        {
            if (!SubSystems.TryGet(out SubstancesSubSystem substances) || substances.Resolver == null)
            {
                return;
            }

            SyncWorkingFromNetworked();
            ReactionResult result = substances.Resolver.Resolve(_working, TemperatureKelvin);
            _awaitsTemperature = result.AwaitsTemperature;
            if (result.Outcome == ReactionOutcome.Success)
            {
                PushWorkingToNetworked();
                RecalculateVolume();
                // The products come out at the mix's temperature; then the reaction's energy moves it.
                KeepTemperatureThroughChange();
                AddHeat(result.EnergyJoules);
                if (LedgerSlot >= 0)
                {
                    Ledger?.Converted(result.Row, result.Batches);
                }

                OnContentsChanged();
            }
            else if (raiseHazards && result.Outcome is ReactionOutcome.NearMiss or ReactionOutcome.Incompatible)
            {
                RaiseHazard(result.Hazard);
            }
        }

        public float GetVolume(ushort reagent)
        {
            SyncWorkingFromNetworked();
            return MixtureOperations.GetVolume(_working, reagent);
        }

        private static ushort IndexOf(string reagentId) => SubstancesSubSystem.IndexOf(reagentId);

        private static ReagentRegistry Registry => SubstancesSubSystem.CurrentRegistry;

        private static ICellAir CellAir =>
            SubSystems.TryGet(out SubstancesSubSystem substances) ? substances.CellAir : null;

        private static MatterLedger Ledger =>
            SubSystems.TryGet(out SubstancesSubSystem substances) ? substances.Ledger : null;

        public Color GetBlendColor()
        {
            SyncWorkingFromNetworked();
            if (!SubSystems.TryGet(out SubstancesSubSystem substances))
            {
                return new Color(1f, 1f, 1f, 0.2f);
            }

            return MixtureOperations.BlendColor(_working, substances.Registry);
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            if (!_poursByHand)
            {
                return System.Array.Empty<IInteraction>();
            }

            return new IInteraction[]
            {
                new TransferSubstanceInteraction(),
                new PourSubstanceInteraction(),
            };
        }

        [Server]
        private void MaybeIgniteFromFlash()
        {
            ReagentRegistry registry = Registry;
            if (registry == null)
            {
                return;
            }

            SyncWorkingFromNetworked();
            float flash = MixtureOperations.LowestFlashPointKelvin(_working, registry);
            bool aboveFlashPoint = _temperatureKelvin.Value >= flash && !float.IsInfinity(flash);
            // Once on crossing the flash point, not every tick it stays there: a tank in a hot room
            // raised (and logged) Ignition every frame.
            if (aboveFlashPoint && !_aboveFlashPoint)
            {
                RaiseHazard(HazardKind.Ignition);
            }

            _aboveFlashPoint = aboveFlashPoint;
        }

        /// <summary>
        /// Server: a bad mix's consequence (chemistry §6, Decision 20). Gas release, ignition and flash-freeze act on the
        /// cell's air through <see cref="ICellAir"/>; a small blast is the blast model's, which listens to
        /// <see cref="HazardOccurred"/>; foam waits for the chemistry gameplay plan.
        /// </summary>
        [Server]
        private void RaiseHazard(HazardKind hazard)
        {
            if (hazard == HazardKind.None)
            {
                return;
            }

            Vector3 position = transform.position;
            ICellAir air = CellAir;
            switch (hazard)
            {
                case HazardKind.GasRelease:
                    ReleaseGases(air, position);
                    break;
                case HazardKind.Ignition:
                    air?.ExposeFlame(position, SubstanceConstants.FlameKelvin);
                    break;
                case HazardKind.FlashFreeze:
                    FlashFreeze(air, position);
                    break;
            }

            HazardOccurred?.Invoke(this, hazard, position);
            Log.Information(this, "Substance hazard {hazard} at {pos}", Logs.Generic, hazard, position);
        }

        /// <summary>
        /// Server: what in the mix has a gas form goes into the cell's air through the ledger, at the mix's temperature; the
        /// heat between the liquid that left and the gas that arrives is the structure's (Decision 67).
        /// </summary>
        [Server]
        private void ReleaseGases(ICellAir air, Vector3 position)
        {
            ReagentRegistry registry = Registry;
            MatterLedger ledger = Ledger;
            if (air == null || registry == null || ledger == null || LedgerSlot < 0 || !air.TryGetSite(position, out MatterSite cell))
            {
                return;
            }

            SyncWorkingFromNetworked();
            float kelvin = TemperatureKelvin;
            for (int i = _working.Count - 1; i >= 0; i--)
            {
                MixtureEntry entry = _working[i];
                if (registry.TryGet(entry.Reagent, out ReagentDefinition definition) && definition.HasGasForm)
                {
                    ledger.TransferNow(Site, cell, entry.Reagent, definition.VolumeMlToMoles(entry.VolumeMl), kelvin);
                }
            }
        }

        /// <summary>
        /// Server: the mix bursts into frost, taking <see cref="SubstanceConstants.FlashFreezeJoulesPerMl"/> from its own heat
        /// and as much from the cell's air: an endothermic burst, so the heat goes into the reaction, not anywhere else.
        /// </summary>
        [Server]
        private void FlashFreeze(ICellAir air, Vector3 position)
        {
            MatterLedger ledger = Ledger;
            if (ledger == null || LedgerSlot < 0)
            {
                return;
            }

            float joules = SubstanceConstants.FlashFreezeJoulesPerMl * CurrentVolumeMl;
            ledger.HeatNow(Site, MatterSite.External(MatterAccount.Structure), joules);
            if (air != null && air.TryGetSite(position, out MatterSite cell))
            {
                ledger.HeatNow(cell, MatterSite.External(MatterAccount.Structure), joules);
            }
        }

        private void HandleEntriesChanged(SyncListOperation op, int index, MixtureEntry oldItem, MixtureEntry newItem, bool asServer)
        {
            if (!asServer)
            {
                SyncWorkingFromNetworked();
                ContentsChanged?.Invoke(this);
            }
        }

        [MatterCopy("mirrors the synced list into the working list")]
        private void SyncWorkingFromNetworked()
        {
            _working.Clear();
            for (int i = 0; i < _entries.Count; i++)
            {
                _working.Add(_entries[i]);
            }
        }

        private void PushWorkingToNetworked()
        {
            _entries.Clear();
            for (int i = 0; i < _working.Count; i++)
            {
                _entries.Add(_working[i]);
            }
        }

        private void RecalculateVolume()
        {
            _currentVolumeMl.Value = MixtureOperations.TotalVolumeMl(_working);
        }

        private void OnContentsChanged()
        {
            ContentsChanged?.Invoke(this);
        }

        private void RegisterHeat()
        {
            if (_heatRegistered || !IsServerInitialized)
            {
                return;
            }

            if (SubSystems.TryGet(out SubstancesSubSystem substances))
            {
                substances.RegisterContainer(this);
                _heatRegistered = true;
            }
        }

        private void UnregisterHeat()
        {
            if (!_heatRegistered)
            {
                return;
            }

            if (SubSystems.TryGet(out SubstancesSubSystem substances))
            {
                substances.UnregisterContainer(this);
            }

            _heatRegistered = false;
        }

        /// <summary>Server: empty of heat but for a vessel at <paramref name="kelvin"/>; contents added after bring their own.</summary>
        private void ResetHeat(float kelvin)
        {
            RecalculateHeatCapacity();
            _heatJoules = _heatCapacity * kelvin;
            PublishTemperature();
        }

        private void RecalculateHeatCapacity()
        {
            SyncWorkingFromNetworked();
            _heatCapacity = ContainerHeat.ContentsHeatCapacity(_working, Registry)
                + ContainerHeat.VesselHeatCapacity(_capacityMl.Value);
        }

        /// <summary>Server: what left or changed took its share of the heat; the temperature stays where it was.</summary>
        private void KeepTemperatureThroughChange()
        {
            float kelvin = TemperatureKelvin;
            RecalculateHeatCapacity();
            _heatJoules = _heatCapacity * kelvin;
            PublishTemperature();
        }

        /// <summary>Server: adds heat (negative takes it), never colder than <see cref="ContainerHeat.ColdestKelvin"/>.</summary>
        [Server]
        private void AddHeat(float joules)
        {
            _heatJoules = Mathf.Max(_heatJoules + joules, _heatCapacity * ContainerHeat.ColdestKelvin);
            PublishTemperature();
        }

        /// <summary>Server: syncs the temperature its heat makes, wakes it to trade heat, and checks the flash point.</summary>
        private void PublishTemperature()
        {
            if (_heatCapacity > 0f)
            {
                _temperatureKelvin.Value = _heatJoules / _heatCapacity;
            }

            if (_heatRegistered && !HeatAwake && SubSystems.TryGet(out SubstancesSubSystem substances))
            {
                substances.WakeContainer(this);
            }

            MaybeIgniteFromFlash();
        }

        /// <summary>
        /// Server, on the exchange stage: posts its heat link with the cell's air for <paramref name="deltaTime"/> seconds
        /// (chemistry §5's venting; Decision 67). Within <see cref="ContainerHeat.SleepKelvin"/> of the air it settles the rest
        /// at once and returns false, to sleep; with no air under it, it sleeps as it is.
        /// </summary>
        [Server]
        [SingleWriter("SS3D.Systems.Substances.SubstancesSubSystem")]
        internal bool PostHeat(MatterLedger ledger, ICellAir air, float deltaTime)
        {
            Vector3 position = transform.position;
            if (ledger == null || LedgerSlot < 0 || air == null || !air.TryGetSite(position, out MatterSite cell)
                || !air.TryGetAir(position, out float airKelvin, out float airCapacity) || airCapacity <= 0f)
            {
                return false;
            }

            bool settle = Mathf.Abs(TemperatureKelvin - airKelvin) <= ContainerHeat.SleepKelvin;
            ledger.PostHeatLink(Site, cell, ContainerHeat.Conductance(_capacityMl.Value), deltaTime, settle);
            if (_isOpen && !(TryGetComponent(out IMatterStowable stowable) && stowable.IsStowed))
            {
                BoilOff(ledger, cell, deltaTime);
            }

            return !settle;
        }

        /// <summary>
        /// Server: what is above its boiling point boils off into <paramref name="air"/> as on a floor (Decision 71): at the
        /// floor's rate, at most what its heat above the boiling point turns to vapour. One with no gas form goes to the structure.
        /// </summary>
        [Server]
        private void BoilOff(MatterLedger ledger, MatterSite air, float deltaTime)
        {
            ReagentRegistry registry = Registry;
            if (registry == null || _heatCapacity <= 0f)
            {
                return;
            }

            _moving.Clear();
            foreach (MixtureEntry entry in Entries)
            {
                _moving.Add(entry);
            }

            foreach (MixtureEntry entry in _moving)
            {
                if (!registry.TryGet(entry.Reagent, out ReagentDefinition reagent) || _heatJoules / _heatCapacity <= reagent.BoilingPointKelvin)
                {
                    continue;
                }

                float rate = reagent.VolumeMlToMoles((MatterPhase.BoilShare * entry.VolumeMl + MatterPhase.BoilLitres * 1000f) * deltaTime);
                float moles = MatterPhase.BoilMoles(rate, _heatJoules / _heatCapacity, reagent.BoilingPointKelvin, _heatCapacity,
                    reagent.LatentHeatOfVaporisation);
                MatterPhase.Boil(ledger, Site, reagent.HasGasForm ? air : MatterSite.External(MatterAccount.Structure), entry.Reagent,
                    moles, reagent.BoilingPointKelvin, reagent.LatentHeatOfVaporisation);
            }
        }

        /// <summary>Server, for the ledger: the moles of <paramref name="reagent"/> it holds.</summary>
        internal float LedgerAvailable(ushort reagent)
        {
            ReagentRegistry registry = Registry;
            return registry != null && registry.TryGet(reagent, out ReagentDefinition definition)
                ? definition.VolumeMlToMoles(GetVolume(reagent))
                : 0f;
        }

        /// <summary>Server, for the ledger: whether it takes <paramref name="reagent"/> at all; the poster keeps to its room.</summary>
        internal bool LedgerAccepts(ushort reagent) => CanTransfer && Registry != null && Registry.TryGet(reagent, out _);

        /// <summary>Server, for the ledger: takes out moles of a reagent and returns the joules they carried.</summary>
        [SingleWriter("SS3D.Systems.Substances.ContainerReservoirs")]
        internal float LedgerTake(ushort reagent, float moles)
        {
            ReagentRegistry registry = Registry;
            if (registry == null || !registry.TryGet(reagent, out ReagentDefinition definition) || moles <= 0f)
            {
                return 0f;
            }

            float kelvin = TemperatureKelvin;
            SyncWorkingFromNetworked();
            float removed = MixtureOperations.Remove(_working, reagent, definition.MolesToVolumeMl(moles));
            if (removed <= 0f)
            {
                return 0f;
            }

            float joules = ContainerHeat.HeatCapacityOf(registry, reagent, removed) * kelvin;
            PushWorkingToNetworked();
            RecalculateVolume();
            _heatJoules -= joules;
            RecalculateHeatCapacity();
            PublishTemperature();
            OnContentsChanged();
            return joules;
        }

        /// <summary>Server, for the ledger: adds moles of a reagent carrying joules; it reacts as after a pour.</summary>
        [SingleWriter("SS3D.Systems.Substances.ContainerReservoirs")]
        internal void LedgerPut(ushort reagent, float moles, float joules)
        {
            ReagentRegistry registry = Registry;
            if (registry == null || !registry.TryGet(reagent, out ReagentDefinition definition) || moles <= 0f)
            {
                return;
            }

            SyncWorkingFromNetworked();
            MixtureOperations.Add(_working, reagent, definition.MolesToVolumeMl(moles), float.MaxValue);
            PushWorkingToNetworked();
            RecalculateVolume();
            _heatJoules += joules;
            RecalculateHeatCapacity();
            PublishTemperature();
            OnContentsChanged();
            ResolveReactionsAfterPour();
        }

        /// <summary>Server, for the ledger: the joules moles of a reagent hold here, as a liquid, at <paramref name="kelvin"/>.</summary>
        internal float LedgerHeatOf(ushort reagent, float moles, float kelvin)
        {
            ReagentRegistry registry = Registry;
            return registry != null && registry.TryGet(reagent, out ReagentDefinition definition)
                ? ContainerHeat.HeatCapacityOf(registry, reagent, definition.MolesToVolumeMl(moles)) * kelvin
                : 0f;
        }

        /// <summary>Server, for the ledger: adds heat; a recipe waiting on its temperature tries again.</summary>
        [SingleWriter("SS3D.Systems.Substances.ContainerReservoirs")]
        internal void LedgerAddHeat(float joules)
        {
            AddHeat(joules);
            if (_awaitsTemperature)
            {
                ResolveReactions(raiseHazards: false);
            }
        }

        /// <summary>Server: whether it sits more than <see cref="ContainerHeat.SleepKelvin"/> off the air under it.</summary>
        internal bool IsOffAir(ICellAir air)
        {
            return air != null && air.TryGetAir(transform.position, out float airKelvin, out float airCapacity) && airCapacity > 0f
                && Mathf.Abs(TemperatureKelvin - airKelvin) > ContainerHeat.SleepKelvin;
        }

        private float SampleAirKelvin()
        {
            ICellAir air = CellAir;
            return air != null && air.TryGetAir(transform.position, out float kelvin, out float _)
                ? kelvin
                : SubstanceConstants.DefaultAmbientKelvin;
        }
    }
}
