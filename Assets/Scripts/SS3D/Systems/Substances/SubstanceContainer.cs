using System;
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
        public bool CanTransfer => !_locked.Value;
        public bool IsEmpty => _currentVolumeMl.Value <= SubstanceConstants.VolumeEpsilonMl;

        /// <summary>Server: the heat in joules it holds, contents and vessel.</summary>
        public float HeatJoules => _heatJoules;

        /// <summary>Server: J/K of the contents and the vessel together.</summary>
        public float HeatCapacity => _heatCapacity;

        /// <summary>Server: whether <see cref="SubstancesSubSystem"/> trades its heat on the matter tick.</summary>
        internal bool HeatAwake { get; set; }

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

                        if (IndexOf(entry.ReagentId) == ReagentRegistry.None)
                        {
                            Log.Error(this, $"{name} starts with '{entry.ReagentId}', which isn't in the reagent registry: it starts without it.");
                            continue;
                        }

                        Add(entry.ReagentId, entry.VolumeMl);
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

        /// <summary>Server: adds some of a reagent by its id, at the air's temperature. Returns 0 for an id the registry doesn't hold.</summary>
        [Server]
        public float Add(string reagentId, float volumeMl) => Add(IndexOf(reagentId), volumeMl);

        /// <summary>Server: adds some of a reagent at the temperature of the air around it, as from a tap or a sink.</summary>
        [Server]
        public float Add(ushort reagent, float volumeMl) => Add(reagent, volumeMl, SampleAirKelvin());

        /// <summary>Server: adds some of a reagent at <paramref name="kelvin"/>; its heat mixes in with what is there.</summary>
        [Server]
        public float Add(ushort reagent, float volumeMl, float kelvin)
        {
            if (!CanTransfer || volumeMl <= 0f || reagent == ReagentRegistry.None)
            {
                return 0f;
            }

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

            return accepted;
        }

        [Server]
        public float Remove(string reagentId, float volumeMl) => Remove(IndexOf(reagentId), volumeMl);

        [Server]
        public float Remove(ushort reagent, float volumeMl)
        {
            if (!CanTransfer)
            {
                return 0f;
            }

            SyncWorkingFromNetworked();
            float removed = MixtureOperations.Remove(_working, reagent, volumeMl);
            if (removed > 0f)
            {
                PushWorkingToNetworked();
                RecalculateVolume();
                KeepTemperatureThroughChange();
                OnContentsChanged();
            }

            return removed;
        }

        [Server]
        public void TransferVolume(SubstanceContainer other, float volumeMl)
        {
            if (other == null || !CanTransfer || !other.CanTransfer || volumeMl <= 0f || IsEmpty)
            {
                return;
            }

            float transfer = Mathf.Min(volumeMl, CurrentVolumeMl, other.RemainingVolumeMl);
            if (transfer <= SubstanceConstants.VolumeEpsilonMl)
            {
                return;
            }

            SyncWorkingFromNetworked();
            List<MixtureEntry> removed = MixtureOperations.RemoveProportional(_working, transfer);
            PushWorkingToNetworked();
            RecalculateVolume();
            float kelvin = TemperatureKelvin;
            KeepTemperatureThroughChange();

            for (int i = 0; i < removed.Count; i++)
            {
                other.Add(removed[i].Reagent, removed[i].VolumeMl, kelvin);
            }

            OnContentsChanged();
        }

        /// <summary>Server: takes out <paramref name="volumeMl"/> of the mixture, or all there is, as what it was made of.</summary>
        [Server]
        public List<MixtureEntry> Take(float volumeMl)
        {
            SyncWorkingFromNetworked();
            List<MixtureEntry> taken = MixtureOperations.RemoveProportional(_working, Mathf.Min(volumeMl, CurrentVolumeMl));
            PushWorkingToNetworked();
            RecalculateVolume();
            KeepTemperatureThroughChange();
            OnContentsChanged();
            return taken;
        }

        [Server]
        public void Empty()
        {
            _entries.Clear();
            _working.Clear();
            RecalculateVolume();
            KeepTemperatureThroughChange();
            OnContentsChanged();
        }

        /// <summary>Server: a pour's reactions, with its bad mixes (chemistry §4, §6).</summary>
        [Server]
        public void ResolveReactionsAfterPour() => ResolveReactions(raiseHazards: true);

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
                OnContentsChanged();
            }
            else if (raiseHazards && result.Outcome is ReactionOutcome.NearMiss or ReactionOutcome.Incompatible)
            {
                RaiseHazard(result.Hazard);
            }
        }

        public float GetVolume(string reagentId) => GetVolume(IndexOf(reagentId));

        public float GetVolume(ushort reagent)
        {
            SyncWorkingFromNetworked();
            return MixtureOperations.GetVolume(_working, reagent);
        }

        private static ushort IndexOf(string reagentId) => SubstancesSubSystem.IndexOf(reagentId);

        private static ReagentRegistry Registry => SubstancesSubSystem.CurrentRegistry;

        private static ICellAir CellAir =>
            SubSystems.TryGet(out SubstancesSubSystem substances) ? substances.CellAir : null;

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

        /// <summary>Server: what in the mix has a gas form goes into the cell's air, at the mix's temperature.</summary>
        [Server]
        private void ReleaseGases(ICellAir air, Vector3 position)
        {
            ReagentRegistry registry = Registry;
            if (air == null || registry == null)
            {
                return;
            }

            SyncWorkingFromNetworked();
            float kelvin = TemperatureKelvin;
            bool released = false;
            for (int i = _working.Count - 1; i >= 0; i--)
            {
                MixtureEntry entry = _working[i];
                if (registry.TryGet(entry.Reagent, out ReagentDefinition definition) && definition.HasGasForm
                    && air.TryAddGas(position, entry.Reagent, definition.VolumeMlToMoles(entry.VolumeMl), kelvin))
                {
                    _working.RemoveAt(i);
                    released = true;
                }
            }

            if (released)
            {
                PushWorkingToNetworked();
                RecalculateVolume();
                KeepTemperatureThroughChange();
                OnContentsChanged();
            }
        }

        /// <summary>
        /// Server: the mix bursts into frost, taking <see cref="SubstanceConstants.FlashFreezeJoulesPerMl"/> from its own heat
        /// and as much from the cell's air: an endothermic burst, so the heat goes into the reaction, not anywhere else.
        /// </summary>
        [Server]
        private void FlashFreeze(ICellAir air, Vector3 position)
        {
            float joules = SubstanceConstants.FlashFreezeJoulesPerMl * CurrentVolumeMl;
            AddHeat(-joules);
            air?.TryAddHeat(position, -joules);
        }

        private void HandleEntriesChanged(SyncListOperation op, int index, MixtureEntry oldItem, MixtureEntry newItem, bool asServer)
        {
            if (!asServer)
            {
                SyncWorkingFromNetworked();
                ContentsChanged?.Invoke(this);
            }
        }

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
        /// Server, on the matter tick: trades heat with the cell's air for <paramref name="deltaTime"/> seconds, posting what
        /// it loses there (chemistry §5's venting). Within <see cref="ContainerHeat.SleepKelvin"/> of the air it settles the
        /// rest at once and returns false, to sleep; with no air under it, it sleeps as it is.
        /// </summary>
        [Server]
        internal bool TickHeat(ICellAir air, float deltaTime)
        {
            Vector3 position = transform.position;
            if (air == null || !air.TryGetAir(position, out float airKelvin, out float airCapacity) || airCapacity <= 0f)
            {
                return false;
            }

            float kelvin = TemperatureKelvin;
            bool settle = Mathf.Abs(kelvin - airKelvin) <= ContainerHeat.SleepKelvin;
            float joules = settle
                ? ContainerHeat.SettleJoules(kelvin, _heatCapacity, airKelvin, airCapacity)
                : ContainerHeat.ExchangeJoules(kelvin, _heatCapacity, airKelvin, airCapacity,
                    ContainerHeat.Conductance(_capacityMl.Value), deltaTime);

            if (joules != 0f && air.TryAddHeat(position, joules))
            {
                _heatJoules -= joules;
                if (_heatCapacity > 0f)
                {
                    _temperatureKelvin.Value = _heatJoules / _heatCapacity;
                }

                MaybeIgniteFromFlash();
                if (_awaitsTemperature)
                {
                    ResolveReactions(raiseHazards: false);
                }
            }

            return !settle;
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
