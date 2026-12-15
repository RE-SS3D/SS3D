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
    /// the prefab's <see cref="_initialMixture"/> names reagents by string id and is seeded on the server only.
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

        private readonly SyncVar<float> _capacityMl = new();

        private readonly SyncVar<float> _currentVolumeMl = new();

        private readonly SyncVar<float> _temperatureKelvin = new(SubstanceConstants.DefaultAmbientKelvin);

        private readonly SyncVar<bool> _locked = new();

        private readonly SyncVar<bool> _initialised = new();

        private readonly SyncList<MixtureEntry> _entries = new();
        private readonly List<MixtureEntry> _working = new();
        private ReadOnlyCollection<MixtureEntry> _workingView;
        private bool _temperatureTickRegistered;
        private bool _aboveFlashPoint;

        public float CapacityMl => _capacityMl.Value;
        public float CurrentVolumeMl => _currentVolumeMl.Value;
        public float RemainingVolumeMl => Mathf.Max(0f, _capacityMl.Value - _currentVolumeMl.Value);
        public float TemperatureKelvin => _temperatureKelvin.Value;
        public bool Locked => _locked.Value;
        public bool PoursByHand => _poursByHand;
        public bool CanTransfer => !_locked.Value;
        public bool IsEmpty => _currentVolumeMl.Value <= SubstanceConstants.VolumeEpsilonMl;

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
            UnregisterTemperatureTick();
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

                _temperatureKelvin.Value = SampleAmbientKelvin();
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

                _initialised.Value = true;
            }

            RegisterTemperatureTick();
        }

        public override void OnStopServer()
        {
            UnregisterTemperatureTick();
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
            _temperatureKelvin.Value = SubstanceConstants.DefaultAmbientKelvin;
            _initialised.Value = true;
        }

        [Server]
        public void SetLocked(bool locked) => _locked.Value = locked;

        [Server]
        public void ChangeCapacity(float newCapacityMl) => _capacityMl.Value = Mathf.Max(0f, newCapacityMl);

        /// <summary>Server: adds some of a reagent by its id. Returns 0 for an id the registry doesn't hold.</summary>
        [Server]
        public float Add(string reagentId, float volumeMl) => Add(IndexOf(reagentId), volumeMl);

        [Server]
        public float Add(ushort reagent, float volumeMl)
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

            for (int i = 0; i < removed.Count; i++)
            {
                other.Add(removed[i].Reagent, removed[i].VolumeMl);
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
            OnContentsChanged();
            return taken;
        }

        [Server]
        public void Empty()
        {
            _entries.Clear();
            _working.Clear();
            RecalculateVolume();
            OnContentsChanged();
        }

        [Server]
        public void ResolveReactionsAfterPour()
        {
            if (!SubSystems.TryGet(out SubstancesSubSystem substances) || substances.Resolver == null)
            {
                return;
            }

            SyncWorkingFromNetworked();
            ReactionResult result = substances.Resolver.Resolve(_working, _temperatureKelvin.Value);
            if (result.Outcome == ReactionOutcome.Success)
            {
                PushWorkingToNetworked();
                RecalculateVolume();
                _temperatureKelvin.Value += result.TemperatureDeltaKelvin;
                OnContentsChanged();
                MaybeIgniteFromFlash();
            }
            else if (result.Outcome is ReactionOutcome.NearMiss or ReactionOutcome.Incompatible)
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
            if (!SubSystems.TryGet(out SubstancesSubSystem substances))
            {
                return;
            }

            SyncWorkingFromNetworked();
            float flash = MixtureOperations.LowestFlashPointKelvin(_working, substances.Registry);
            bool aboveFlashPoint = _temperatureKelvin.Value >= flash && !float.IsInfinity(flash);
            // Once on crossing the flash point, not every tick it stays there: a tank in a hot room
            // raised (and logged) Ignition every frame.
            if (aboveFlashPoint && !_aboveFlashPoint)
            {
                RaiseHazard(HazardKind.Ignition);
            }

            _aboveFlashPoint = aboveFlashPoint;
        }

        [Server]
        private void RaiseHazard(HazardKind hazard)
        {
            if (hazard == HazardKind.None)
            {
                return;
            }

            HazardOccurred?.Invoke(this, hazard, transform.position);
            substancesLogHazard(hazard);
        }

        private void substancesLogHazard(HazardKind hazard)
        {
            Log.Information(this, "Substance hazard {hazard} at {pos}", Logs.Generic, hazard, transform.position);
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

        private void RegisterTemperatureTick()
        {
            if (_temperatureTickRegistered || !IsServerInitialized)
            {
                return;
            }

            if (SubSystems.TryGet(out SubstancesSubSystem substances))
            {
                substances.RegisterContainer(this);
                _temperatureTickRegistered = true;
            }
        }

        private void UnregisterTemperatureTick()
        {
            if (!_temperatureTickRegistered)
            {
                return;
            }

            if (SubSystems.TryGet(out SubstancesSubSystem substances))
            {
                substances.UnregisterContainer(this);
            }

            _temperatureTickRegistered = false;
        }

        [Server]
        internal void TickTemperature(float deltaTime)
        {
            float ambient = SampleAmbientKelvin();
            _temperatureKelvin.Value = Mathf.Lerp(
                _temperatureKelvin.Value,
                ambient,
                1f - Mathf.Exp(-SubstanceConstants.TemperatureDecayPerSecond * deltaTime));
            MaybeIgniteFromFlash();
        }

        private float SampleAmbientKelvin()
        {
            ICellTemperatures cells = SubSystems.TryGet(out SubstancesSubSystem substances) ? substances.CellTemperatures : null;
            return cells != null && cells.TryGetTemperatureAt(transform.position, out float kelvin)
                ? kelvin
                : SubstanceConstants.DefaultAmbientKelvin;
        }
    }
}
