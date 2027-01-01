using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.ScreenEffects;
using SS3D.Systems.Screens;
using SS3D.Systems.Tile;
using System;
using System.Collections.Generic;
using UnityEngine;
#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
namespace SS3D.Systems.Health
{
    /// <summary>
    /// Server-authoritative health controller for humanoids. Owns zone damage, organs, and systemic pools.
    /// </summary>
    public class HumanHealthController : NetworkActor, IDamageNotifier
    {
        private readonly ZoneDamageState[] _zones = new ZoneDamageState[HealthConstants.ZoneCount];
        private readonly List<OrganState> _organs = new();
        private OrganState[] _organBuffer = System.Array.Empty<OrganState>();
        private readonly List<IHealthEffectModifier> _modifiers = new();

        private SystemicPools _pools = SystemicPools.Default;
        private ShockState _shock = ShockState.None;
        private float _unsteadyUntil;
        /// <summary>Held Downed until treated in full (<see cref="ForceDowned"/>).</summary>
        private bool _heldDown;
        private Entity _entity;
        private WoundVfx _woundVfx;
        private HumanAnatomyController _anatomy;
        private Ragdoll _ragdoll;
        private HumanoidCombatController _combatController;
        private HumanoidBodyStateMachine _bodyState;
        private WornGear _wornGear;
        private WornGear Worn => _wornGear ??= new WornGear(gameObject);
        private EvaGearController _evaGear;
        private bool _deathTriggered;
        private readonly CorpseRuin _ruin = new();
        private HealthBodyPresentation _presentation;
        private Collider _chestZoneCollider;
        private bool _chestZoneColliderResolved;

        private HealthBodyPresentation Presentation => _presentation ??= new HealthBodyPresentation(GetComponent<Ragdoll>());
        private bool _drivingLocalPresentation;
        private HealthEnvironmentState _environment = HealthEnvironmentState.SafeDefault;
        private readonly HealthVocalAudio _vocalAudio = new();

        private readonly SyncVar<HealthSnapshot> _snapshot = new(HealthSnapshot.Default);

        private readonly SyncVar<HealthDebugDetail> _debugDetail = new();

        /// <summary>
        /// Raised whenever the synced snapshot is assigned — from SyncVar OnChange and from
        /// <see cref="PublishSnapshot"/> on the host (FishNet may skip OnChange for server assigns).
        /// Main HUD and other local-owner consumers subscribe here.
        /// </summary>
        public event Action<HealthSnapshot> SnapshotChanged;

        /// <summary>
        /// Server only: raised when a hit lands (brute or burn above zero). Timed steps cancel on it
        /// (<see cref="SS3D.Interactions.DelayedInteraction.CancelOnDamage"/>).
        /// </summary>
        public event Action ServerDamaged;

        public HealthSnapshot Snapshot => _snapshot.Value;

        public HealthDebugDetail DebugDetail => _debugDetail.Value;

        /// <summary>
        /// The chest zone's collider, found once: the chest is never severed, and hit resolution reads it on every
        /// round (<see cref="ZoneTargetResolver.LateralSide(HumanHealthController, Vector3)"/>). Null if the body has none.
        /// </summary>
        public Collider ChestZoneCollider
        {
            get
            {
                if (!_chestZoneColliderResolved)
                {
                    _chestZoneCollider = FindChestZoneCollider();
                    _chestZoneColliderResolved = true;
                }

                return _chestZoneCollider;
            }
        }

        private Collider FindChestZoneCollider()
        {
            ZoneTargetCollider[] colliders = GetComponentsInChildren<ZoneTargetCollider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i].Zone == BodyZone.Chest && colliders[i].TryGetComponent(out Collider physicsCollider))
                {
                    return physicsCollider;
                }
            }

            return null;
        }

        public float GetStoredOrganFunction(OrganType type)
        {
            for (int i = 0; i < _organs.Count; i++)
            {
                if (_organs[i].Type == type)
                {
                    return _organs[i].FunctionPercent;
                }
            }

            return 100f;
        }

        /// <summary>
        /// Relative brute damage (0..1) for a body zone, normalised against the disabled threshold.
        /// Replaces the legacy FootBodyPart.RelativeDamage the gait/limp presentation used to read.
        /// </summary>
        public float GetZoneBruteFraction(BodyZone zone)
        {
            int index = (int)zone;
            if (index < 0 || index >= _zones.Length)
            {
                return 0f;
            }

            float fraction = _zones[index].Brute / HealthConstants.DisabledThreshold;
            return fraction < 0f ? 0f : (fraction > 1f ? 1f : fraction);
        }

        protected override void OnStart()
        {
            base.OnStart();
            InitializeDefaults();
            _entity = GetComponent<Entity>();
            _evaGear = GetComponent<EvaGearController>();
            _woundVfx = GetComponent<WoundVfx>();
            if (_woundVfx == null)
            {
                _woundVfx = gameObject.AddComponent<WoundVfx>();
            }

            _anatomy = GetComponent<HumanAnatomyController>();
            if (_anatomy == null)
            {
                _anatomy = gameObject.AddComponent<HumanAnatomyController>();
            }

            _anatomy.Initialize(this);
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            if (_entity != null)
            {
                _entity.OnMindChanged += HandleMindChangedForLocalFeedback;
                InitialAssignLocalFeedback();
            }

            _woundVfx?.ApplySnapshot(_snapshot.Value);
            ApplySeveranceVisualsFromSnapshot(_snapshot.Value);
            ApplyScreenEffectsFromSnapshot(_snapshot.Value);
        }

        /// <summary>
        /// Server: every spawned body with health, so a blast finds them without a scene scan (tech-debt P2.5; P6.4
        /// generalizes this into a registry).
        /// </summary>
        public static IReadOnlyCollection<HumanHealthController> ServerInstances => ServerBodies;

        private static readonly HashSet<HumanHealthController> ServerBodies = new();

        [SS3D.Attributes.SessionReset(SS3D.Attributes.StateScope.Round)]
        private static int ResetServerBodies() => SessionScope.Clear(ServerBodies);

        /// <summary>Every body ticks on one shared channel of <see cref="SimulationClock"/>; map loads don't pause it.</summary>
        private static SimulationChannel HealthChannel =>
            SimulationClock.GetOrCreate("health", HealthConstants.TickIntervalSeconds, pausedByWorldSuspension: false);

        /// <summary>Every enabled body on this peer (debug overlay, console targets); <see cref="ServerInstances"/> is the server's spawned set.</summary>
        protected override void OnEnabled()
        {
            base.OnEnabled();
            SceneRegistry<HumanHealthController>.Register(this);
        }

        protected override void OnDisabled()
        {
            SceneRegistry<HumanHealthController>.Unregister(this);
            base.OnDisabled();
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            ServerBodies.Remove(this);
            HealthChannel.Unsubscribe(HandleHealthTick);
            if (_ragdoll != null)
            {
                _ragdoll.OnKnockdownChanged -= HandleKnockdownChanged;
            }
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            ServerBodies.Add(this);
            if (_ragdoll == null)
            {
                _ragdoll = GetComponent<Ragdoll>();
            }

            if (_ragdoll != null)
            {
                _ragdoll.OnKnockdownChanged += HandleKnockdownChanged;
            }

            HealthChannel.Subscribe(HandleHealthTick);
            EnsureBuiltinOrgans();
            OrganSimulation.EnsureDefaultOrgans(_organs);
            PublishSnapshot();
        }

        protected override void OnDestroyed()
        {
            ServerBodies.Remove(this);
            HealthChannel.Unsubscribe(HandleHealthTick);
            if (_entity != null)
            {
                _entity.OnMindChanged -= HandleMindChangedForLocalFeedback;
            }

            ClearScreenEffectsIfDriving();

            base.OnDestroyed();
        }

        private void InitializeDefaults()
        {
            for (int i = 0; i < _zones.Length; i++)
            {
                _zones[i] = ZoneDamageState.Default;
            }

            _pools = SystemicPools.Default;
            _shock = ShockState.None;
        }

        public void RegisterOrgan(OrganInstance organ)
        {
            if (_organs.Exists(o => o.Type == organ.Type))
            {
                return;
            }

            _organs.Add(OrganState.Default(organ.Type));
        }

        public void UnregisterOrgan(OrganInstance organ)
        {
            _organs.RemoveAll(o => o.Type == organ.Type);
        }

        public void RegisterModifier(IHealthEffectModifier modifier)
        {
            if (!_modifiers.Contains(modifier))
            {
                _modifiers.Add(modifier);
            }
        }

        public void UnregisterModifier(IHealthEffectModifier modifier)
        {
            _modifiers.Remove(modifier);
        }

        /// <summary>Where the hit about to land this frame comes from (the attacker's hand or muzzle): its reaction pushes away from it. A <paramref name="thrown"/> item's only hurts.</summary>
        public void ServerNoteHitFrom(Vector3 origin, Vector3? struckAt = null, bool thrown = false)
        {
            if (this.RefuseOnClient()) return;
            _notedHit.NoteFrom(origin, struckAt, thrown);
        }

        private readonly NotedHit _notedHit = new();

        protected override void OnAwake()
        {
            base.OnAwake();
            _snapshot.OnChange += SyncSnapshot;
        }

        public void ApplyDamage(BodyZone zone, MeleeDamagePacket packet)
        {
            if (this.RefuseOnClient()) return;
            ApplyDamage(zone, packet.Brute, packet.Burn, packet.Side, packet.BruteType);

            if (packet.CanSever)
            {
                TrySeverZone(zone);
            }
        }

        public void ApplyDamage(
            BodyZone zone,
            float brute,
            float burn,
            HitSide side = HitSide.Center,
            BruteType bruteType = BruteType.Blunt)
        {
            if (this.RefuseOnClient()) return;
            if (EntityInvincibility.IsInvincible(this))
            {
                return;
            }

            int index = (int)zone;
            if (index < 0 || index >= _zones.Length)
            {
                return;
            }

            _notedHit.NoteZone(zone);
            float preArmor = brute + burn;
            (WoundSeverity before, float landedBrute, float landedBurn) = LandHit(zone, brute, burn, side, bruteType);
            ReactToHit(zone, before, preArmor, landedBrute, landedBurn);
            CorpseRuin.TryBurst(this, _deathTriggered, _zones);
        }

        /// <summary>Server: one zone's hit through its armor into its wounds, pain and organs. The body's reaction is <see cref="ReactToHit"/>.</summary>
        private (WoundSeverity Before, float Brute, float Burn) LandHit(BodyZone zone, float brute, float burn, HitSide side,
            BruteType bruteType, float share = 1f, float? sealBrute = null, bool publish = true)
        {
            if (this.RefuseOnClient()) return default;
            int index = (int)zone;
            float incomingBrute = brute;
            float incomingBurn = burn;
            (brute, burn) = WornArmor.ServerAbsorb(Worn, zone, brute, burn, bruteType, share, sealBrute);

            ZoneDamageState state = _zones[index];
            WoundSeverity before = HealthSimulation.ApplyZoneHit(ref state, zone, brute, burn, bruteType);
            _zones[index] = state;
            _ruin.AddHeat(burn, _zones);
            _shock = ShockSimulation.AddPain(_shock, _modifiers, ShockSimulation.HitPain(
                zone, brute, burn, incomingBrute - brute, incomingBurn - burn, before, state.Severity));
            OrganSimulation.ApplyZoneDamageToOrgans(zone, brute, burn, _organs, side);

            if (publish)
            {
                PublishSnapshot((zone, before, state));
            }

            return (before, brute, burn);
        }

        /// <summary>Server: what everyone sees and hears of a hit that landed, and what it does to the victim's stance.</summary>
        private void ReactToHit(BodyZone zone, WoundSeverity before, float preArmor, float brute, float burn)
        {
            if (this.RefuseOnClient()) return;
            // Only a heavy hit cancels what the victim is doing; an ordinary one only flinches (combat.md §5).
            if (HitReaction.IsStagger(preArmor))
            {
                ServerDamaged?.Invoke();
            }

            // Dead / unminded corpses must not flash the ghost's screen — Owner may still be valid
            // briefly if SetMind(null) has not run yet; never TargetRpc after death latch.
            if (brute + burn > 0f
                && Owner.IsValid
                && !_deathTriggered
                && _snapshot.Value.State != HealthState.Dead)
            {
                RpcHitFlash(Owner, HitReaction.ViewKickAmplitude(preArmor));
            }

            if (preArmor > 0f && !_notedHit.Thrown)
            {
                ApplyHitReaction(zone, before, preArmor);
            }

            if (brute >= HealthConstants.BloodSprayMinBrute)
            {
                float intensity = Mathf.Clamp01(brute / HealthConstants.BloodSprayFullBrute);
                RpcBloodImpactBurst(zone, intensity, _notedHit.OffsetFrom(Transform.position));
                _vocalAudio.PlayHitImpact(this, intensity);
                _vocalAudio.TryPainScream(Transform.position, brute, MayVocalize());
            }
        }

        /// <summary>Where the hit landing this frame came from, if its attacker said (<see cref="ServerNoteHitFrom"/>).</summary>
        public Vector3? NotedHitFrom => _notedHit.From;

        /// <summary>The ragdoll bone of the zone a hit landed on this frame (<see cref="NotedHit"/>), if one did.</summary>
        public HumanBodyBones? NotedHitBone => _notedHit.Bone;

        /// <summary>
        /// The body's reaction to a hit, from its damage before armor (combat.md §5): a heavy hit staggers a standing
        /// body, any other hit only flinches it, and a hit on a wounded leg trips a sprinting one (health.md §5).
        /// Ragdolled bodies don't react.
        /// </summary>
        private void ApplyHitReaction(BodyZone zone, WoundSeverity before, float preArmor)
        {
            if (this.RefuseOnClient()) return;
            if (_ragdoll == null)
            {
                _ragdoll = GetComponent<Ragdoll>();
            }

            if (_deathTriggered || (_ragdoll != null && _ragdoll.Presentation.IsRagdolled()))
            {
                return;
            }

            if (_bodyState == null)
            {
                _bodyState = GetComponent<HumanoidBodyStateMachine>();
            }

            bool standing = _ragdoll == null || _ragdoll.Presentation == BodyPresentationState.Locomotion;
            if (standing && _ragdoll != null && _bodyState != null
                && HitReaction.ShouldTrip(zone, before, _bodyState.Snapshot.MovementSpeed))
            {
                _ragdoll.ServerKnockdownAtLeast(HealthConstants.SprintTripSeconds);
                return;
            }

            if (_combatController == null)
            {
                _combatController = GetComponent<HumanoidCombatController>();
            }

            if (standing && HitReaction.IsStagger(preArmor) && _combatController != null)
            {
                float t = Mathf.Clamp01(preArmor / (HealthConstants.HeavyHitStaggerDamage * 2f));
                // Keep stagger through most of the flinch clip so Additive Flinch weight can lerp out softly.
                _combatController.OnHitReceived(Mathf.Lerp(0.55f, 0.85f, t), NotedHitFrom, _notedHit.Struck);
                return;
            }

            _bodyState?.ApplyFlinch(HitReaction.FlinchStrength(preArmor), NotedHitFrom, _notedHit.Struck);
        }

        /// <summary>
        /// One blast (explosives-destruction.md §5): enough force past the bomb armor bursts the body; otherwise every zone
        /// takes its share, and the body reacts once, to the whole of it.
        /// </summary>
        public void ServerApplyBlast(float force)
        {
            if (this.RefuseOnClient()) return;
            if (EntityInvincibility.IsInvincible(this))
            {
                return;
            }

            Span<float> passed = stackalloc float[HealthConstants.ZoneCount];
            for (int i = 0; i < passed.Length; i++)
            {
                passed[i] = WornArmor.BlastPassed(Worn, (BodyZone)i);
            }

            if (BlastInjury.Bursts(BlastInjury.ForceThrough(force, passed)) && HumanGibbing.TryServerGib(this, out _))
            {
                return;
            }

            WoundSeverity chestBefore = _zones[(int)BodyZone.Chest].Severity;
            float landed = 0f;
            for (int i = 0; i < passed.Length; i++)
            {
                if (!_zones[i].IsSevered)
                {
                    // The suit's seal feels the blast once and whole, at the chest. Only an arm's hit drops what its hand holds.
                    float share = BlastInjury.Share((BodyZone)i);
                    landed += LandHit((BodyZone)i, force * share * passed[i], 0f, HitSide.Center, BruteType.Blunt, share,
                        sealBrute: i == (int)BodyZone.Chest ? force : 0f,
                        publish: (BodyZone)i is BodyZone.LeftArm or BodyZone.RightArm).Brute;
                }
            }

            PublishSnapshot();

            _notedHit.NoteZone(BodyZone.Chest);
            ReactToHit(BodyZone.Chest, chestBefore, force, landed, 0f);
            CorpseRuin.TryBurst(this, _deathTriggered, _zones);
        }

        /// <summary>Whether an intact worn piece with <see cref="ArmorProfile.BlocksStun"/> covers this zone.</summary>
        public bool ServerZoneBlocksStun(BodyZone zone)
        {
            if (this.RefuseOnClient()) return false;
            return WornArmor.BlocksStun(Worn, zone);
        }

        public void ApplyTreatment(BodyZone zone, float bruteHeal = 0f, float burnHeal = 0f, bool stopBleeding = false, bool applySplint = false)
        {
            if (this.RefuseOnClient()) return;
            int index = (int)zone;
            if (index < 0 || index >= _zones.Length)
            {
                return;
            }

            ZoneDamageState state = _zones[index];
            state.Brute = Mathf.Max(0f, state.Brute - bruteHeal);
            state.Burn = Mathf.Max(0f, state.Burn - burnHeal);

            if (stopBleeding)
            {
                state.BleedingRate = 0f;
            }

            if (applySplint && !state.IsSevered)
            {
                state.IsSplinted = true;
            }

            HealthSimulation.RefreshZoneDerivedState(ref state, zone);
            if (!stopBleeding)
            {
                HealthSimulation.RefreshBleeding(ref state, zone);
            }

            _zones[index] = state;

            PublishSnapshot();
        }

        /// <summary>
        /// Another player pulled this body up (<see cref="Interactions.HelpUpInteraction"/>): shock drops under the stand
        /// line and the body is unsteady for a few seconds. Refused when the rules no longer allow it.
        /// </summary>
        public bool ServerHelpUp()
        {
            if (this.RefuseOnClient()) return false;
            if (!ShockSimulation.CanBeHelpedUp(_snapshot.Value))
            {
                return false;
            }

            _shock = ShockSimulation.HelpUp(_shock);
            _unsteadyUntil = Time.time + HealthConstants.UnsteadySeconds;
            PublishSnapshot();
            return true;
        }

        public void ApplyBloodTransfusion(float bloodRestore = HealthConstants.TransfusionBloodRestore)
        {
            if (this.RefuseOnClient()) return;
            _pools = HealthSimulation.ApplyBloodTransfusion(_pools, bloodRestore, HealthSimulation.BloodCapacity(_zones));
            PublishSnapshot();
        }

        /// <summary>
        /// Sets one systemic pool outright (<see cref="HealthSimulation.WithPool"/>). Testing and admin tool: the <c>blood</c>
        /// console command, the admin inspector. Returns false, changing nothing, on an invincible body.
        /// </summary>
        public bool SetPool(SystemicPool pool, float value)
        {
            if (this.RefuseOnClient()) return false;
            if (EntityInvincibility.IsInvincible(this))
            {
                return false;
            }

            _pools = HealthSimulation.WithPool(_pools, pool, value);
            PublishSnapshot();
            return true;
        }

        public void ApplyOxyRelief(float oxyRelief = HealthConstants.OxygenTankOxyRelief)
        {
            if (this.RefuseOnClient()) return;
            _pools = HealthSimulation.ApplyOxyRelief(_pools, oxyRelief);
            PublishSnapshot();
        }

        /// <summary>
        /// Forces the canonical brain-death trigger (Documents/design/health.md — death has
        /// exactly one trigger, brain function reaching zero) instead of ghosting the entity
        /// directly. Used by admin tooling so it doesn't bypass health state.
        /// </summary>
        public void ForceBrainDeath()
        {
            if (this.RefuseOnClient()) return;
            OrganSimulation.SetOrganFunction(_organs, OrganType.Brain, 0f);
            PublishSnapshot();
            TriggerDeath();
        }

        public void ApplyAntitoxin(float toxinReduction = HealthConstants.AntitoxinReduction)
        {
            if (this.RefuseOnClient()) return;
            _pools = HealthSimulation.ApplyAntitoxin(_pools, toxinReduction);
            PublishSnapshot();
        }

        public void ApplyCpr()
        {
            if (this.RefuseOnClient()) return;
            _pools = HealthSimulation.ApplyOxyRelief(_pools, HealthConstants.CprOxyRelief);
            PublishSnapshot();
        }

        /// <summary>
        /// Puts the body Downed through shock and keeps it there until <see cref="RestoreSystemicPools"/> (a full heal).
        /// Testing tool: the <c>down</c> console command.
        /// </summary>
        public void ForceDowned()
        {
            if (this.RefuseOnClient()) return;
            _heldDown = true;
            _shock.Shock = Mathf.Max(_shock.Shock, HealthConstants.ShockDownedThreshold);
            PublishSnapshot();
        }

        public void RestoreSystemicPools()
        {
            if (this.RefuseOnClient()) return;
            _heldDown = false;
            _pools = SystemicPools.Default;
            _shock = ShockState.None;
            PublishSnapshot();
        }

        public void RestoreOrgans()
        {
            if (this.RefuseOnClient()) return;
            for (int i = 0; i < _organs.Count; i++)
            {
                OrganState organ = _organs[i];
                organ.FunctionPercent = 100f;
                organ.IsCritical = false;
                _organs[i] = organ;
            }

            PublishSnapshot();
        }

        public DefibrillatorOutcome TryDefibrillate(BodyZone zone)
        {
            if (this.RefuseOnClient()) return default;
            DefibrillatorOutcome outcome = HealthSimulation.ApplyDefibrillation(zone, _organs, _zones, out float burnApplied);
            if (burnApplied > 0f)
            {
                int chestIndex = (int)BodyZone.Chest;
                ZoneDamageState chest = _zones[chestIndex];
                HealthSimulation.RefreshBleeding(ref chest, BodyZone.Chest);
                _zones[chestIndex] = chest;
            }

            PublishSnapshot();
            return outcome;
        }

        public bool TrySeverZone(BodyZone zone, bool force = false)
        {
            if (this.RefuseOnClient()) return false;
            if (!force && EntityInvincibility.IsInvincible(this))
            {
                return false;
            }

            if (!HealthSimulation.IsSeverableZone(zone) || HumanGibbing.HasBurst(NetworkObject)) // its limbs already flew
            {
                return false;
            }

            int index = (int)zone;
            if (index < 0 || index >= _zones.Length)
            {
                return false;
            }

            ZoneDamageState state = _zones[index];
            if (state.IsSevered)
            {
                return false;
            }

            if (!force && state.Severity < WoundSeverity.Disabled)
            {
                return false;
            }

            WoundSeverity before = state.Severity;
            HealthSimulation.ApplySeverance(ref state);
            _zones[index] = state;
            _shock = ShockSimulation.AddPain(_shock, _modifiers, ShockSimulation.TierSpikes(zone, before, WoundSeverity.Severed));

            _anatomy.ExecuteServerSeverance(zone);
            RpcApplySeveranceVisuals(zone);
            RpcBloodImpactBurst(zone, 1f, Vector3.zero);
            PublishSnapshot();
            return true;
        }

        [ObserversRpc(RunLocally = true)]
        private void RpcApplySeveranceVisuals(BodyZone zone)
        {
            _anatomy?.ApplyVisualSeverance(zone);
        }

        [ObserversRpc(RunLocally = true)]
        private void RpcBloodImpactBurst(BodyZone zone, float intensity, Vector3 struckAt)
        {
            _woundVfx?.PlayImpactBurst(zone, intensity, struckAt);
        }

        /// <summary>Dead, unconscious and ragdolled bodies don't vocalize; flesh impact sounds still play.</summary>
        private bool MayVocalize()
        {
            if (_deathTriggered || _snapshot.Value.State == HealthState.Dead || !_snapshot.Value.IsConscious)
            {
                return false;
            }

            if (_ragdoll == null)
            {
                _ragdoll = GetComponent<Ragdoll>();
            }

            return _ragdoll == null || !_ragdoll.Presentation.IsRagdolled();
        }

        public void TickHealth(float atmosphereO2 = 1f, float toxinIntake = HealthConstants.BaseToxinIntake)
        {
            if (this.RefuseOnClient()) return;
            OrganSimulation.TickOrganFunction(_pools, _organs, _modifiers.Exists(modifier => modifier.HoldsCritical), OrganSimulation.MendsIn(_snapshot.Value.State));
            _pools = HealthSimulation.TickPools(_pools, _zones, _organs, HealthSimulation.IsBreathStopped(_modifiers) ? 0f : atmosphereO2, toxinIntake, HealthSimulation.IsToxinRecoveryStopped(_modifiers));

            if (_modifiers.Count > 0)
            {
                // One copy per tick, into a reused buffer: modifiers read organ state and their writes were never kept.
                if (_organBuffer.Length != _organs.Count)
                    _organBuffer = new OrganState[_organs.Count];

                _organs.CopyTo(_organBuffer);
                for (int i = 0; i < _modifiers.Count; i++)
                {
                    BodyChange.Tick(_modifiers[i], ref _pools, _organBuffer, _zones, _organs);
                }
            }

            _shock = ShockSimulation.Tick(_shock, ShockSimulation.Floor(_zones, _pools.BloodVolumeRatio));
            if (_heldDown)
            {
                _shock.Shock = Mathf.Max(_shock.Shock, HealthConstants.ShockDownedThreshold);
            }

            PublishSnapshot();
            if (MayVocalize())
            {
                _vocalAudio.Tick(Transform.position, _snapshot.Value, HealthSimulation.IsBreathStopped(_modifiers));
            }

            if (_snapshot.Value.State == HealthState.Dead)
            {
                TriggerDeath();
            }
        }

        private void HandleHealthTick()
        {
            if (!IsServerInitialized || StowRegistry.IsInStasis(gameObject)) // stasis bed, health.md §6
            {
                return;
            }

            if (_deathTriggered)
            {
                TickCorpse();
                return;
            }

            TickHealthFromEnvironment();
        }

        /// <summary>Server: a dead body only burns, in a fire or hot air, and is ash in the end (<see cref="CorpseRuin"/>).</summary>
        private void TickCorpse()
        {
            if (this.RefuseOnClient()) return;
            if (HealthEnvironmentSettings.AtmosphericDamageDisabled || EntityInvincibility.IsInvincible(this)
                || HumanGibbing.HasBurst(NetworkObject) || _ruin.TryBurnToAsh(this, _zones))
            {
                return;
            }

            float heat = HealthEnvironmentExposure.HeatBurnDamage(WornSeal.Apply(Worn, SampleEnvironmentAtBody()));
            if (heat > 0f)
            {
                BurnEveryZone(heat, heat);
                PublishSnapshot();
            }
        }

        private void BurnEveryZone(float burn, float heat)
        {
            for (int zone = 0; zone < _zones.Length; zone++)
            {
                if (!_zones[zone].IsSevered)
                {
                    ApplyEnvironmentalZoneBurn((BodyZone)zone, burn);
                    _ruin.AddHeat(heat, _zones);
                }
            }
        }

        private void TickHealthFromEnvironment()
        {
            if (HealthEnvironmentSettings.AtmosphericDamageDisabled)
            {
                _environment = HealthEnvironmentState.SafeDefault;
                TickHealth(atmosphereO2: 1f, toxinIntake: HealthConstants.BaseToxinIntake);
                return;
            }

            // Invincibility stops the harm, not the reading: its owner still sees what the air is doing.
            _environment = ApplyInternals(WornSeal.Apply(Worn, SampleEnvironmentAtBody()));
            if (EntityInvincibility.IsInvincible(this))
            {
                TickHealth(atmosphereO2: 1f, toxinIntake: HealthConstants.BaseToxinIntake);
                return;
            }

            ApplyEnvironmentalExposure(_environment);
            ApplyBreathExchange(_environment);
            PlasmaBreath.Inhale(_environment, Transform.position, LungFunction01(), _evaGear != null ? _evaGear.ServerBreathingTank() : null, this);
            TickHealth(_environment.AtmosphereBreathability);
        }

        /// <summary>
        /// While internals are on, the breath comes from the tank and is drawn from it (armor.md §3).
        /// </summary>
        private HealthEnvironmentState ApplyInternals(HealthEnvironmentState env)
        {
            GasTankItemExtension tank = _evaGear != null ? _evaGear.ServerBreathingTank() : null;
            if (tank == null)
            {
                return env;
            }

            GasTankMix breathed = tank.Contents;
            tank.ServerDraw(HealthEnvironmentExposure.BreathOxygenMoles(1f, LungFunction01()));
            return HealthEnvironmentExposure.BreatheFromTank(env, breathed, tank.Fill);
        }

        private float LungFunction01()
        {
            return HealthSimulation.IsBreathStopped(_modifiers) ? 0f : HealthSimulation.StoredLungFunction01(_organs);
        }

        private HealthEnvironmentState SampleEnvironmentAtBody()
        {
            if (!SubSystems.TryGet(out TileSubSystem tiles)
                || tiles.CurrentMap == null
                || !SubSystems.TryGet(out AtmosSubSystem atmos)
                || atmos.Simulation == null || StowRegistry.IsInPipe(gameObject)) // in a disposal pipe, disposal.md §8
            {
                return HealthEnvironmentState.SafeDefault;
            }

            TileCoord coord = tiles.QueryService.WorldToTile(Transform.position);
            AtmosSimulation simulation = atmos.Simulation;

            HumanoidSupportState support = HumanoidSpaceSupport.GetDeckAt(Transform.position);
            if (support == HumanoidSupportState.Unknown)
            {
                // Map/AOI not ready — same spirit as missing Tile/Atmos above.
                return HealthEnvironmentState.SafeDefault;
            }

            // Off the atmos grid (past chunk extents) or no plenum: open space stays vacuum.
            if (support == HumanoidSupportState.Unsupported)
            {
                if (simulation.TryGetCellDebugInfo(coord, out AtmosCellDebugInfo vacuumInfo))
                {
                    return HealthEnvironmentExposure.FromVacuumCell(
                        vacuumInfo.Temperature,
                        vacuumInfo.BurnIntensity);
                }

                return HealthEnvironmentExposure.FromVacuumCell(
                    AtmosConstants.SpaceTemperature,
                    burnIntensity: 0f);
            }

            if (!simulation.TryGetCellDebugInfo(coord, out AtmosCellDebugInfo info))
            {
                // Floor present but atmos cell missing (init gap) — do not treat as space.
                return HealthEnvironmentState.SafeDefault;
            }

            if (info.State == AtmosCellState.Vacuum)
            {
                return HealthEnvironmentExposure.FromVacuumCell(info.Temperature, info.BurnIntensity);
            }

            if (AtmosAreaSampler.TrySampleTile(coord, simulation, out AtmosAreaSample sample))
            {
                return HealthEnvironmentExposure.FromTileSample(sample, isVacuum: false, info.BurnIntensity);
            }

            // Empty / zero-mole cell that isn't flagged vacuum yet — treat as unbreathable.
            return HealthEnvironmentExposure.FromVacuumCell(info.Temperature, info.BurnIntensity);
        }

        private void ApplyEnvironmentalExposure(HealthEnvironmentState env)
        {
            // Heat / cold / fire: surface burn across the whole body (slow per zone).
            float burn = HealthEnvironmentExposure.EnvironmentalBurnDamage(
                env.TemperatureKelvin,
                env.BurnIntensity,
                env.IsSealed,
                env.HeatProtection,
                env.ColdProtection);
            if (burn > 0f)
            {
                BurnEveryZone(burn, HealthEnvironmentExposure.HeatBurnDamage(env));
            }

            // Pressure extremes: lung barotrauma — not chest burn.
            float lungDamage = HealthEnvironmentExposure.PressureLungDamage(
                env.PressureKpa,
                env.IsVacuum,
                env.IsSealed);
            if (lungDamage > 0f)
            {
                OrganSimulation.ApplyLungDamage(_organs, lungDamage);
            }
        }

        private void ApplyEnvironmentalZoneBurn(BodyZone zone, float burn)
        {
            int index = (int)zone;
            if (index < 0 || index >= _zones.Length || burn <= 0f)
            {
                return;
            }

            ZoneDamageState state = _zones[index];
            if (state.IsSevered)
            {
                return;
            }

            state.Burn += burn;
            HealthSimulation.RefreshZoneDerivedState(ref state, zone);
            HealthSimulation.RefreshBleeding(ref state, zone);

            _zones[index] = state;
            // Temp/fire burn is dermal — do not cascade chest burn into heart/lung organ
            // damage here; pressure owns lung trauma via ApplyLungDamage.
        }

        private void ApplyBreathExchange(HealthEnvironmentState env)
        {
            // Internals breathe from the tank and exhale nothing into the room, so atmos cells stay asleep.
            if (!env.HasSample || env.IsVacuum || env.OnInternals || env.AtmosphereBreathability <= 0f)
            {
                return;
            }

            if (!SubSystems.TryGet(out TileSubSystem tiles)
                || tiles.CurrentMap == null
                || !SubSystems.TryGet(out AtmosSubSystem atmos)
                || atmos.Simulation == null)
            {
                return;
            }

            float request = HealthEnvironmentExposure.BreathOxygenMoles(
                env.AtmosphereBreathability,
                LungFunction01());
            if (request <= 0f)
            {
                return;
            }

            TileCoord coord = tiles.QueryService.WorldToTile(Transform.position);
            HealthEnvironmentExposure.ExchangeBreath(atmos.LedgerSite, coord, request);
        }

        private void TriggerDeath()
        {
            if (this.RefuseOnClient()) return;
            if (_deathTriggered)
            {
                return;
            }

            _deathTriggered = true;

            _notedHit.ThrowCorpse(_ragdoll);

            if (TryGetComponent(out Human human))
            {
                human.Kill();
            }
        }

        internal void PublishSnapshot()
        {
            if (this.RefuseOnClient()) return;
            PublishSnapshot(armDropHit: null);
        }

        /// <param name="armDropHit">The hit just landed, if any: it may drop what that arm's hand holds.</param>
        private void PublishSnapshot((BodyZone Zone, WoundSeverity Before, ZoneDamageState After)? armDropHit)
        {
            if (this.RefuseOnClient()) return;
            HealthSnapshot snapshot = HealthSimulation.BuildSnapshot(_pools, _zones, _organs, _shock, _snapshot.Value.State);
            snapshot = Senses.Apply(Nerves.Apply(Tripping.Apply(Drunkenness.Apply(HealthSimulation.ApplyUnsteady(snapshot, Time.time < _unsteadyUntil), _modifiers), _modifiers), _modifiers), _modifiers, Senses.Now, Senses.TickSeconds);
            snapshot.Environment = _environment;
            bool lostArmControl = _snapshot.Value.CanUseArms && !snapshot.CanUseArms;
            int dropArms = HealthSimulation.HeldItemDropMask(_snapshot.Value, snapshot, armDropHit);

            _snapshot.Value = snapshot;
            _debugDetail.Value = HealthDebugDetail.FromStates(_zones, _organs);

            HealthBodyPresentation.DropHeldItems(this, lostArmControl, dropArms);

            // Do not rely on SyncVar OnChange for this — FishNet may not invoke it on the
            // server when assigning the snapshot, which left unconscious players walking.
            if (!_deathTriggered)
            {
                Presentation.Apply(snapshot);
            }

            // Same host gap for local screen overlays and HUD alert consumers.
            ApplyScreenEffectsFromSnapshot(snapshot);
            _vocalAudio.OnSnapshot(Transform.position, snapshot);
            SnapshotChanged?.Invoke(snapshot);
        }

        private void SyncSnapshot(HealthSnapshot oldValue, HealthSnapshot newValue, bool asServer)
        {
            _woundVfx?.ApplySnapshot(newValue);
            ApplySeveranceVisualsFromSnapshot(newValue);
            ApplyScreenEffectsFromSnapshot(newValue);
            SnapshotChanged?.Invoke(newValue);
        }

        [TargetRpc(RunLocally = true)]
        private void RpcHitFlash(NetworkConnection target, float viewKick)
        {
            // Belt-and-suspenders: only flash while this body still has a local living mind.
            if (!IsLocalOwnerMind() || _deathTriggered || _snapshot.Value.State == HealthState.Dead)
            {
                return;
            }

            SubSystems.GetOrNull<ScreenEffectsSubSystem>()?.TriggerHitFlash();
            // The victim's own view kicks with the flinch (combat.md §5).
            if (SceneRegistry<CameraFollow>.Count > 0)
            {
                SceneRegistry<CameraFollow>.All[0].AddImpulse(viewKick, HealthConstants.ViewKickSeconds);
            }
        }

        private void ApplyScreenEffectsFromSnapshot(HealthSnapshot snapshot)
        {
            if (!IsLocalOwnerMind())
            {
                return;
            }

            _drivingLocalPresentation = true;
            ScreenEffectsSubSystem effects = SubSystems.Get<ScreenEffectsSubSystem>();
            PersonalAudioSubSystem personalAudio = SubSystems.Get<PersonalAudioSubSystem>();
            if (snapshot.State == HealthState.Dead)
            {
                HealthScreenEffectMapper.Clear(effects);
                AtmosScreenEffectMapper.Clear(effects);
                HealthPersonalAudioMapper.Clear(personalAudio);
                return;
            }

            HealthScreenEffectMapper.Apply(snapshot, effects);
            AtmosScreenEffectMapper.Apply(snapshot.Environment, effects, transform);
            HealthPersonalAudioMapper.Apply(snapshot, personalAudio);
        }

        private void ClearScreenEffectsIfDriving()
        {
            if (!_drivingLocalPresentation)
            {
                return;
            }

            _drivingLocalPresentation = false;
            ScreenEffectsSubSystem effects = SubSystems.Get<ScreenEffectsSubSystem>();
            HealthScreenEffectMapper.Clear(effects);
            AtmosScreenEffectMapper.Clear(effects);
            HealthPersonalAudioMapper.Clear(SubSystems.Get<PersonalAudioSubSystem>());
        }

        private bool IsLocalOwnerMind()
        {
            return _entity != null && _entity.HasMind && _entity.Mind.IsOwner;
        }

        /// <summary>Server: a body that stood up from a timed knockdown goes straight back to what health says.</summary>
        private void HandleKnockdownChanged(bool knockedDown)
        {
            if (knockedDown && IsServerInitialized) _vocalAudio.PlayBodyFall(Transform.position);
            else if (IsServerInitialized && !_deathTriggered) Presentation.Apply(_snapshot.Value);
        }

        private void ApplySeveranceVisualsFromSnapshot(HealthSnapshot snapshot)
        {
            if (_anatomy == null)
            {
                return;
            }

            for (int i = 0; i < HealthConstants.ZoneCount; i++)
            {
                if (snapshot.IsZoneSevered((BodyZone)i))
                {
                    _anatomy.ApplyVisualSeverance((BodyZone)i);
                }
            }
        }

        private void HandleMindChangedForLocalFeedback(Mind mind)
        {
            if (mind == null || !mind.IsOwner)
            {
                ClearScreenEffectsIfDriving();
                return;
            }

            ApplyScreenEffectsFromSnapshot(_snapshot.Value);
        }

        private void InitialAssignLocalFeedback()
        {
            if (_entity.Mind != null && _entity.Mind.IsOwner)
            {
                HandleMindChangedForLocalFeedback(_entity.Mind);
            }
        }

        private void EnsureBuiltinOrgans()
        {
            AttachOrganIfMissing("HumanBrain", OrganType.Brain);
            AttachOrganIfMissing("HumanHeart", OrganType.Heart);
            AttachOrganIfMissing("HumanLungLeft", OrganType.LeftLung);
            AttachOrganIfMissing("HumanLungRight", OrganType.RightLung);
            AttachOrganIfMissing("HumanLiver", OrganType.Liver);
        }

        private void AttachOrganIfMissing(string objectName, OrganType type)
        {
            Transform[] transforms = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                if (transforms[i].name != objectName)
                {
                    continue;
                }

                OrganInstance organ = transforms[i].GetComponent<OrganInstance>();
                if (organ == null)
                {
                    organ = transforms[i].gameObject.AddComponent<OrganInstance>();
                }

                organ.Configure(type);
                return;
            }
        }
    }
}
