using SS3D.Attributes;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// A body's stomach and blood reagent mixes (2026-12_matter-model.md phase 3, Decisions 7, 8 and 15). Server-only:
    /// nothing here syncs; the health scanner reads it on the server. Drinking puts a reagent in the stomach, injecting puts it
    /// in the blood. On every health tick (<see cref="IHealthEffectModifier"/>) the stomach passes some on to the blood, the
    /// blood's reagents move the pools and are metabolised (<see cref="BodyChemistry"/>), and blood lost since the last tick is
    /// shed, with its share of the blood's reagents, for <see cref="WoundVfx"/> to drip on the floor.
    /// <para>
    /// On the exchange ledger (Decisions 63 and 65) the body is three sites: its stomach, its blood (the blood pool itself
    /// and the reagents in it) and what it has shed. A body keeps its own temperature, so what comes in arrives at
    /// <see cref="BodyKelvin"/> (the difference to metabolism) and what leaves carries body heat.
    /// </para>
    /// </summary>
    [MatterReservoir]
    public sealed class BodyReagents : MonoBehaviour, IHealthEffectModifier, IIngestor, IInjectable, IInhaler
    {
        /// <summary>A body's kelvin, what comes in is brought to and what leaves carries.</summary>
        public const float BodyKelvin = 310.15f;

        [SerializeField]
        private HumanHealthController _health;

        private readonly List<MixtureEntry> _stomach = new();
        private readonly List<MixtureEntry> _blood = new();
        private readonly List<MixtureEntry> _shed = new();
        private float _lastBloodRatio = 1f;
        private bool _drunkOut;
        private bool _asleep;
        private float _lungWear;
        private BodyRadiation _radiation;
        private HumanoidBodyStateMachine _stateMachine;
        private BodySite _stomachSite;
        private BodySite _bloodSite;
        private BodySite _shedSite;
        private MatterLedger _ledger;

        /// <summary>Server: what the stomach holds, by registry index.</summary>
        public IReadOnlyList<MixtureEntry> Stomach => _stomach;

        /// <summary>Server: the reagents in the blood besides blood itself, by registry index.</summary>
        public IReadOnlyList<MixtureEntry> Blood => _blood;

        /// <summary>Server: what the body has shed and not yet dripped: blood and the reagents it carried, mL by registry index.</summary>
        public IReadOnlyList<MixtureEntry> Shed => _shed;

        /// <inheritdoc/>
        public float Drunk { get; private set; }

        /// <inheritdoc/>
        public bool PassedOut => _drunkOut || _asleep;

        /// <inheritdoc/>
        public bool HoldsCritical { get; private set; }

        /// <inheritdoc/>
        public bool DullsPain { get; private set; }

        /// <inheritdoc/>
        public BodyChange Change { get; private set; }

        /// <inheritdoc/>
        public float Trip { get; private set; }

        /// <inheritdoc/>
        public bool Stimulates { get; private set; }

        /// <inheritdoc/>
        public float Shake => Addictions.Shake;

        /// <inheritdoc/>
        public int Withdrawal => Addictions.Stage;

        /// <summary>Server: what the body is hooked on.</summary>
        public BodyAddictions Addictions { get; } = new();

        /// <summary>Server: how sedated the body is (<see cref="Sedation"/>).</summary>
        public float SedationLevel { get; private set; }

        private static ReagentRegistry Registry => SubstancesSubSystem.CurrentRegistry;

        private float BloodPoolMl => _health != null
            ? _health.Snapshot.Pools.BloodVolumeRatio * HealthConstants.BodyBloodLitres * 1000f
            : 0f;

        private void Awake()
        {
            if (_health == null)
            {
                _health = GetComponent<HumanHealthController>();
            }

            _stateMachine = GetComponent<HumanoidBodyStateMachine>();
            _radiation = GetComponent<BodyRadiation>();
            _stomachSite = new BodySite(this, BodyPart.Stomach);
            _bloodSite = new BodySite(this, BodyPart.Blood);
            _shedSite = new BodySite(this, BodyPart.Shed);
        }

        private void OnEnable() => _health?.RegisterModifier(this);

        private void OnDisable()
        {
            _health?.UnregisterModifier(this);
            if (_ledger != null)
            {
                MatterHolderReservoirs holders = _ledger.Holders(MatterSiteKind.Body);
                holders.Unregister(_stomachSite);
                holders.Unregister(_bloodSite);
                holders.Unregister(_shedSite);
                _ledger = null;
            }
        }

        private enum BodyPart : byte
        {
            Stomach,
            Blood,
            Shed,
        }

        /// <summary>Server: the stomach's ledger site; none before substances are up.</summary>
        public MatterSite StomachSite => SiteOf(_stomachSite);

        /// <summary>Server: the blood's ledger site (the pool and its reagents); none before substances are up.</summary>
        public MatterSite BloodSite => SiteOf(_bloodSite);

        /// <summary>Server: the ledger site of what the body has shed; none before substances are up.</summary>
        public MatterSite ShedSite => SiteOf(_shedSite);

        /// <summary>Server: drinks or swallows <paramref name="volumeMl"/> of a reagent from <paramref name="from"/>. Returns the mL the stomach took.</summary>
        public float ServerIngest(ushort reagent, float volumeMl, MatterAccount from = MatterAccount.Admin)
        {
            float room = BodyChemistry.StomachCapacityMl - MixtureOperations.TotalVolumeMl(_stomach);
            return Receive(StomachSite, reagent, Mathf.Min(volumeMl, room), from);
        }

        /// <inheritdoc/>
        public bool CanSwallow => _health == null || _health.Snapshot.State != HealthState.Dead;

        /// <inheritdoc/>
        public float StomachRoomMl => Mathf.Max(0f, BodyChemistry.StomachCapacityMl - MixtureOperations.TotalVolumeMl(_stomach));

        /// <summary>
        /// Server: drinks up to <paramref name="volumeMl"/> of what pours from <paramref name="vessel"/>, capped by the stomach's
        /// room, through the ledger. It arrives at body heat; the heat it took to warm or cool it is metabolism's, as a dose's is.
        /// </summary>
        public float ServerIngestFrom(SubstanceContainer vessel, float volumeMl, bool silent = false)
        {
            MatterSite stomach = StomachSite;
            float drunk = vessel != null && !stomach.IsNone
                ? vessel.TransferToSite(stomach, volumeMl, StomachRoomMl, BodyKelvin, MatterAccount.Metabolism)
                : 0f;
            if (!silent && drunk > SubstanceConstants.VolumeEpsilonMl)
            {
                MouthAudio.PlayDrink(this);
            }

            return drunk;
        }

        /// <summary>
        /// Server: injects <paramref name="volumeMl"/> of a reagent from <paramref name="from"/> into the blood. Blood itself
        /// refills the blood volume, as a transfusion does. Returns the mL the blood took.
        /// </summary>
        public float ServerInject(ushort reagent, float volumeMl, MatterAccount from = MatterAccount.Admin)
        {
            float room = reagent != ReagentRegistry.None && reagent == CoreReagents.Blood
                ? HealthConstants.BodyBloodLitres * 1000f - BloodPoolMl
                : BodyChemistry.BloodReagentCapacityMl - MixtureOperations.TotalVolumeMl(_blood);
            return Receive(BloodSite, reagent, Mathf.Min(volumeMl, room), from);
        }

        /// <inheritdoc/>
        public float BloodRoomMl => Mathf.Max(0f, BodyChemistry.BloodReagentCapacityMl - MixtureOperations.TotalVolumeMl(_blood));

        /// <inheritdoc/>
        public float ServerInhaleFrom(SubstanceContainer smoke, float volumeMl, float lungWear)
        {
            _lungWear += lungWear;
            return ServerInjectFrom(smoke, volumeMl);
        }

        /// <summary>
        /// Server: injects up to <paramref name="volumeMl"/> of what pours from <paramref name="vessel"/> into the blood, capped by
        /// its room for reagents, through the ledger; it arrives at body heat, as a drink does (<see cref="ServerIngestFrom"/>).
        /// </summary>
        public float ServerInjectFrom(SubstanceContainer vessel, float volumeMl)
        {
            MatterSite blood = BloodSite;
            return vessel != null && !blood.IsNone
                ? vessel.TransferToSite(blood, volumeMl, BloodRoomMl, BodyKelvin, MatterAccount.Metabolism)
                : 0f;
        }

        /// <summary>
        /// Server: someone shakes this body (<see cref="HelpTouchRules"/>). It wakes on the next tick if the drink or the sedative
        /// has worn below the line that put it out; a dose still that strong keeps it under.
        /// </summary>
        public void ServerShakeAwake()
        {
            _drunkOut &= Drunkenness.PassedOut(Drunk, false);
            _asleep &= Sedation.IsAsleep(SedationLevel, false);
        }

        /// <summary>Server: empties the stomach and blood mixes, and what was shed, to the admin account (an admin full heal).</summary>
        public void ServerClear()
        {
            Drunk = 0f;
            _drunkOut = false;
            _asleep = false;
            SedationLevel = 0f;
            Trip = 0f;
            HoldsCritical = false;
            DullsPain = false;
            Stimulates = false;
            _lungWear = 0f;
            Addictions.Clear();
            Change = default;
            MatterLedger ledger = Ledger;
            if (ledger == null)
            {
                return;
            }

            SendAll(ledger, StomachSite, _stomach, MatterAccount.Admin);
            SendAll(ledger, BloodSite, _blood, MatterAccount.Admin);
            SendAll(ledger, ShedSite, _shed, MatterAccount.Admin);
        }

        /// <summary>
        /// Server: everything the body holds, its blood pool included, leaves to <paramref name="to"/> (a gibbed body's, to
        /// metabolism, which its pools of blood then come out of).
        /// </summary>
        public void ServerRelease(MatterAccount to)
        {
            MatterLedger ledger = Ledger;
            ReagentDefinition blood = Registry?.Get(CoreReagents.Blood);
            if (ledger == null)
            {
                return;
            }

            SendAll(ledger, StomachSite, _stomach, to);
            SendAll(ledger, BloodSite, _blood, to);
            SendAll(ledger, ShedSite, _shed, to);
            if (blood != null && _health != null)
            {
                ledger.TransferNow(BloodSite, MatterSite.External(to), CoreReagents.Blood, blood.VolumeMlToMoles(BloodPoolMl));
            }
        }

        /// <inheritdoc/>
        public bool StopsToxinRecovery => Drunk >= Drunkenness.PoisonedFrom || BodyChemistry.StopsToxinRecovery(_blood, Registry);

        /// <inheritdoc/>
        public void ApplyTick(ref SystemicPools pools, OrganState[] organs)
        {
            if (_lastBloodRatio > 0f && pools.BloodVolumeRatio < _lastBloodRatio)
            {
                // The blood lost leaves the pool for the shed, with its share of the blood's reagents: the body's own move.
                BodyChemistry.TakeShare(_blood, (_lastBloodRatio - pools.BloodVolumeRatio) / _lastBloodRatio, _shed);
                ushort blood = CoreReagents.Blood;
                if (blood != ReagentRegistry.None)
                {
                    float lostMl = (_lastBloodRatio - pools.BloodVolumeRatio) * HealthConstants.BodyBloodLitres * 1000f;
                    MixtureOperations.Add(_shed, blood, lostMl, float.PositiveInfinity);
                }
            }

            float seconds = HealthConstants.TickIntervalSeconds;
            BodyChemistry.Absorb(_stomach, _blood, seconds);
            float liver = HealthSimulation.GetOrganFunction(organs, OrganType.Liver, pools.BloodVolumeRatio) / 100f;
            Drunk = Drunkenness.Step(Drunk, _blood, Registry, CoreReagents.Water, seconds);
            _drunkOut = Drunkenness.PassedOut(Drunk, _drunkOut);
            StepSedation(seconds);
            StepTrip(seconds);
            (HoldsCritical, DullsPain, Stimulates) = BodyChemistry.Holds(_blood, Registry);
            Stumble(seconds);
            Addictions.Tick(_blood, Registry, liver, seconds);
            for (int i = 0; i < Addictions.Lines.Count; i++)
            {
                Tell(Addictions.Lines[i]);
            }

            Cough(seconds);
            SystemicPools moved = BodyChemistry.Metabolise(_blood, Registry, liver, seconds, pools, out BodyChange change);

            moved = BodyChemistry.Move(moved, BodyPool.Toxin, Drunkenness.ToxinRate(Drunk) * seconds);
            change.Lungs = _lungWear;
            _lungWear = 0f;

            // Invincibility stops the harm, not the metabolism.
            if (!EntityInvincibility.IsInvincible(this))
            {
                pools = moved;
                Change = change;
                if (change.Irradiation < 0f && _radiation != null && _radiation.IsIrradiated)
                {
                    _radiation.ServerApplyAntitoxin(-change.Irradiation);
                }
            }
            else
            {
                Change = default;
            }

            _lastBloodRatio = pools.BloodVolumeRatio;
        }

        private void StepSedation(float seconds)
        {
            float before = SedationLevel;
            SedationLevel = Sedation.Step(before, Sedation.Target(_blood, Registry), seconds);
            _asleep = Sedation.IsAsleep(SedationLevel, _asleep);
            TellAsItPasses(Sedation.DrowsyFrom, before, SedationLevel, Sedation.DrowsyLine);
        }

        private void StepTrip(float seconds)
        {
            float before = Trip;
            Trip = Tripping.Step(before, Tripping.Target(_blood, Registry), seconds);
            TellAsItPasses(Tripping.FeltFrom, before, Trip, Tripping.ComesOnLine);
        }

        private void TellAsItPasses(float from, float before, float now, string line)
        {
            if (before < from && now >= from)
            {
                Tell(line);
            }
        }

        // A line only this body reads.
        private void Tell(string line)
        {
            if (line != null && _health != null && _health.NetworkObject != null)
            {
                InteractionNarration.Raise(new InteractionNarration(line, Sedation.OnlyThePatient, null, _health.NetworkObject, null));
            }
        }

        // For want of a smoke, or for too much of it in the air: seen and heard by everyone near.
        private void Cough(float seconds)
        {
            if (_health == null || !_health.Snapshot.IsConscious)
            {
                return;
            }

            float often = 1f / Addictions.CoughEverySeconds;
            if (!_health.Snapshot.Environment.OnInternals)
            {
                often += SmokeCough.PerSecond(HealthEnvironmentExposure.TobaccoSmokeMolesRound(gameObject), Addictions[AddictionKind.Nicotine].IsHooked);
            }

            if (Random.value < seconds * often)
            {
                MouthAudio.PlayCough(this);
                InteractionNarration.Raise(new InteractionNarration(Addiction.CoughsLine, 0, _health.NetworkObject, null, null));
            }
        }

        // Very drunk, a walking body loses its footing now and then.
        private void Stumble(float seconds)
        {
            if (Drunk >= Drunkenness.StumblesFrom && _stateMachine != null && _stateMachine.Snapshot.State == BodyState.Locomotion
                && _stateMachine.Snapshot.Locomotion is LocomotionMode.Walk or LocomotionMode.Run && Random.value < seconds / Drunkenness.StumbleEverySeconds)
            {
                _stateMachine.ApplyStagger(Drunkenness.StumbleSeconds);
            }
        }

        private MatterLedger Ledger
        {
            get
            {
                MatterLedger ledger = SubSystems.TryGet(out SubstancesSubSystem substances) ? substances.Ledger : null;
                if (!ReferenceEquals(ledger, _ledger))
                {
                    _stomachSite.LedgerSlot = -1;
                    _bloodSite.LedgerSlot = -1;
                    _shedSite.LedgerSlot = -1;
                    _ledger = ledger;
                }

                return ledger;
            }
        }

        private MatterSite SiteOf(BodySite site)
        {
            MatterLedger ledger = Ledger;
            return ledger != null ? MatterSite.Body(ledger.Holders(MatterSiteKind.Body).Register(site)) : default;
        }

        private float Receive(MatterSite site, ushort reagent, float volumeMl, MatterAccount from)
        {
            ReagentDefinition definition = Registry?.Get(reagent);
            MatterLedger ledger = Ledger;
            if (definition == null || ledger == null || site.IsNone || volumeMl <= 0f)
            {
                return 0f;
            }

            float moles = ledger.TransferNow(MatterSite.External(from), site, reagent, definition.VolumeMlToMoles(volumeMl), BodyKelvin,
                MatterAccount.Metabolism);
            return definition.MolesToVolumeMl(moles);
        }

        /// <summary>Server: puts the body in a stage of withdrawal (<see cref="BodyAddictions.Set"/>), with none of the drug left in it to stop that.</summary>
        public void ServerSetAddiction(AddictionKind kind, int stage)
        {
            MatterLedger ledger = Ledger;
            if (ledger != null && stage > 0)
            {
                SendAll(ledger, StomachSite, _stomach, MatterAccount.Admin, kind);
                SendAll(ledger, BloodSite, _blood, MatterAccount.Admin, kind);
            }

            Addictions.Set(kind, stage);
        }

        // All of it, or only the drugs of a kind.
        private void SendAll(MatterLedger ledger, MatterSite site, List<MixtureEntry> entries, MatterAccount to, AddictionKind only = AddictionKind.None)
        {
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                MixtureEntry entry = entries[i];
                ReagentDefinition definition = Registry?.Get(entry.Reagent);
                if (only != AddictionKind.None && (definition == null || definition.Addiction != only))
                {
                    continue;
                }

                if (definition != null)
                {
                    ledger.TransferNow(site, MatterSite.External(to), entry.Reagent, definition.VolumeMlToMoles(entry.VolumeMl));
                }

                entries.RemoveAll(left => left.Reagent == entry.Reagent);
            }
        }

        private float VolumeOf(BodyPart part, ushort reagent)
        {
            if (part == BodyPart.Blood && reagent != ReagentRegistry.None && reagent == CoreReagents.Blood)
            {
                return BloodPoolMl;
            }

            List<MixtureEntry> entries = part == BodyPart.Stomach ? _stomach : part == BodyPart.Blood ? _blood : _shed;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Reagent == reagent)
                {
                    return entries[i].VolumeMl;
                }
            }

            return 0f;
        }

        private float RemoveMl(BodyPart part, ushort reagent, float volumeMl)
        {
            if (part == BodyPart.Blood && reagent != ReagentRegistry.None && reagent == CoreReagents.Blood)
            {
                float taken = Mathf.Min(volumeMl, BloodPoolMl);
                _health.ApplyBloodTransfusion(-taken / (HealthConstants.BodyBloodLitres * 1000f));
                _lastBloodRatio = _health.Snapshot.Pools.BloodVolumeRatio;
                return taken;
            }

            return MixtureOperations.Remove(part == BodyPart.Stomach ? _stomach : part == BodyPart.Blood ? _blood : _shed, reagent, volumeMl);
        }

        private void AddMl(BodyPart part, ushort reagent, float volumeMl)
        {
            if (part == BodyPart.Blood && reagent != ReagentRegistry.None && reagent == CoreReagents.Blood)
            {
                _health.ApplyBloodTransfusion(volumeMl / (HealthConstants.BodyBloodLitres * 1000f));
                _lastBloodRatio = _health.Snapshot.Pools.BloodVolumeRatio;
                return;
            }

            MixtureOperations.Add(part == BodyPart.Stomach ? _stomach : _blood, reagent, volumeMl, float.PositiveInfinity);
        }

        // One part of the body as a ledger holder, in moles at the ledger and mL inside, at body temperature.
        private sealed class BodySite : IMatterHolder
        {
            private readonly BodyReagents _body;
            private readonly BodyPart _part;

            public BodySite(BodyReagents body, BodyPart part)
            {
                _body = body;
                _part = part;
            }

            public int LedgerSlot { get; set; } = -1;

            public float Available(ushort reagent)
            {
                ReagentDefinition definition = Registry?.Get(reagent);
                return definition != null ? definition.VolumeMlToMoles(_body.VolumeOf(_part, reagent)) : 0f;
            }

            // Nothing goes back into what was shed; blood itself only into a living pool.
            public bool Accepts(ushort reagent) =>
                _part != BodyPart.Shed && Registry?.Get(reagent) != null && (_part == BodyPart.Stomach || _body._health != null);

            public float Take(ushort reagent, float moles)
            {
                ReagentDefinition definition = Registry?.Get(reagent);
                if (definition == null)
                {
                    return 0f;
                }

                float taken = _body.RemoveMl(_part, reagent, definition.MolesToVolumeMl(moles));
                return HeatOf(reagent, definition.VolumeMlToMoles(taken), BodyKelvin);
            }

            public void Put(ushort reagent, float moles, float joules)
            {
                ReagentDefinition definition = Registry?.Get(reagent);
                if (definition != null && moles > 0f)
                {
                    _body.AddMl(_part, reagent, definition.MolesToVolumeMl(moles));
                }
            }

            public float HeatOf(ushort reagent, float moles, float kelvin)
            {
                ReagentDefinition definition = Registry?.Get(reagent);
                return definition != null ? ContainerHeat.HeatCapacityOf(Registry, reagent, definition.MolesToVolumeMl(moles)) * kelvin : 0f;
            }

            // A body keeps its own temperature: nothing links heat to it.
            public bool TryGetHeat(out float kelvin, out float capacity)
            {
                kelvin = 0f;
                capacity = 0f;
                return false;
            }

            public void AddHeat(float joules)
            {
                // TryGetHeat is false, so the ledger never calls this.
            }
        }
    }
}
