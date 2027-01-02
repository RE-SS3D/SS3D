using FishNet.Connection;
using FishNet.Object;
using SS3D.Attributes;
using SS3D.Core.Behaviours;
using SS3D.Core;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Procedural;
using System;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// Central authority for humanoid body state, capabilities, and animation intents.
    /// Resolves #1060 design: state drives animation and movement permissions.
    /// </summary>
    [RequireComponent(typeof(AnimationOrchestrator))]
    public class HumanoidBodyStateMachine : NetworkActor
    {
        public event Action<BodyAnimationSnapshot> OnSnapshotChanged;
        public event Action<BodyState, BodyState> OnBodyStateChanged;
        public event Action<BodyCapabilities> OnCapabilitiesChanged;

        /// <summary>The server's packed body state (<see cref="BodyAnimationSnapshot.Pack"/>), sent as an event on change.</summary>
        private uint _packedSnapshot;

        /// <summary>
        /// The motion (<see cref="BodyMotionSample"/>): the producer's own, the newest received on the server, and the one at
        /// the render tick everywhere else (<see cref="BodyTimeline"/>).
        /// </summary>
        private float _aimYaw, _aimPitch;

        /// <summary>
        /// Server, for a body an owner drives: the motion at the render tick, which the body is drawn with here while gameplay
        /// reads the newest (<see cref="ShowMotion"/>).
        /// </summary>
        private BodyMotionSample _shownMotion;
        private bool _showsTimeline;

        /// <summary>Combat aim yaw (degrees). Used for melee connect-frame raycasts.</summary>
        public float AimYaw => _aimYaw;

        /// <summary>Combat aim pitch (degrees). Used for melee connect-frame raycasts.</summary>
        public float AimPitch => _aimPitch;

        /// <summary>Body-local strafe and forward axes in gait units (walk 0.3, run 1.0; negative Z backpedals).</summary>
        private float _movementVelX, _movementVelZ;

        /// <summary>Injury weights, server-set from health and sent as one event (<see cref="InjuryCode"/>).</summary>
        private float _injuredArmLeft, _injuredArmRight, _injuredLeg;

        /// <summary>Where the last flinch or stagger came from (<see cref="HitDirectionCode"/>), from the event it came with.</summary>
        private byte _hitDirection;

        /// <summary>The latest one-shot (<see cref="TriggerCode"/>), from its event.</summary>
        private uint _trigger;

        /// <summary>
        /// The procedural body draws this humanoid on every peer, over the Animator that keeps evaluating underneath
        /// (procedural humanoid animation effort, Phase 5, decision 50). Server-set: the <c>procedural</c> console command, or
        /// <see cref="ProceduralAnimationSettings.OnByDefault"/> for every body that spawns and can walk. A skeleton
        /// (<c>HumanSkeleton</c>) only ever lies there, and this would stand it up in an idle pose.
        /// </summary>
        private bool _proceduralBody;

        /// <summary>The owner's movement input (<see cref="MovementIntentCode"/>), for the other peers' procedural bodies.</summary>
        private ushort _movementIntent = MovementIntentCode.None;

        [SerializeField] private float _staggerDuration = 0.3f;

        private BodyAnimationSnapshot _snapshot = BodyAnimationSnapshot.Default;
        private BodyState _previousBodyState = BodyState.Locomotion;
        private float _staggerTimer;
        /// <summary>Sitting: the server's sequence and the owner's seated controls (catalog U23).</summary>
        private BodySeating _seating;
        private AnimationOrchestrator _orchestrator;
        private Ragdoll _ragdoll;
        /// <summary>The body's one replicated channel; a ghost has none, and each peer shows its (floating) state itself.</summary>
        private BodyTimeline _timeline;


        public BodyAnimationSnapshot Snapshot => _snapshot;
        /// <summary>
        /// What the state allows. Seated, the body turns once down (spinning a fixed seat), and moves too in a rolling one;
        /// the seat follows it (<c>SeatAnchor</c>).
        /// </summary>
        public BodyCapabilities Capabilities => StowRegistry.IsStowed(gameObject) || ClimbRegistry.IsRecovering(gameObject) ? BodyCapabilities.None()
            : _snapshot.State != BodyState.Seated ? BodyCapabilities.ForState(_snapshot.State)
            : SeatRegistry.IsRolling(gameObject) || SeatRegistry.TryGetVehicle(gameObject, out _) ? BodyCapabilities.RollingSeat()
            : SeatRegistry.IsSpinning(gameObject) ? BodyCapabilities.SpinningSeat()
            : BodyCapabilities.ForState(BodyState.Seated);
        public HumanoidCombatMode CombatMode => _snapshot.CombatMode;

        /// <summary>How many one-shot events this peer has applied, wrapping: what <c>mppm:body-timeline</c> watches.</summary>
        public byte OneShotsApplied { get; private set; }

        /// <summary>Where the last flinch or stagger came from, relative to the body (<see cref="HitDirectionCode"/>; 0: unknown).</summary>
        public byte HitDirection => _hitDirection;

        /// <summary>The procedural body draws this humanoid (see <see cref="ServerSetProceduralBody"/>).</summary>
        public bool ProceduralBody => _proceduralBody;

        /// <summary>
        /// Where the owner's input means this body to go, planar world m/s, at the tick this peer shows the body; false for a
        /// body no one drives.
        /// </summary>
        public bool TryGetMovementIntent(out Vector3 velocity) =>
            MovementIntentCode.TryDecode(_showsTimeline ? _shownMotion.Intent : _movementIntent, out velocity);

        /// <summary>The owner: its input, which the body's timeline sends to the other peers each tick it changes.</summary>
        public void SubmitMovementIntent(bool driven, Vector3 velocity)
        {
            if (IsOwner)
            {
                _movementIntent = driven ? MovementIntentCode.Encode(velocity) : MovementIntentCode.None;
            }
        }

        /// <summary>Whoever drove the body no longer does: it means to stand until a new owner says otherwise.</summary>
        public override void OnOwnershipServer(NetworkConnection previousOwner)
        {
            base.OnOwnershipServer(previousOwner);
            _movementIntent = MovementIntentCode.None;
            _showsTimeline = false;
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _orchestrator = GetComponent<AnimationOrchestrator>();
            _ragdoll = GetComponent<Ragdoll>();
            _timeline = GetComponent<BodyTimeline>();
            _seating = new BodySeating(this);
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            ProceduralAnimationSettings settings = Coimbra.ScriptableSettings.GetOrFind<ProceduralAnimationSettings>();
            if (settings != null && settings.OnByDefault && TryGetComponent(out HumanoidController _))
            {
                _proceduralBody = true;
            }

            ApplyProceduralBody();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            ApplyProceduralBody();
        }

        /// <summary>Draws this humanoid with the procedural body on every client, or back with the Animator alone.</summary>
        public void ServerSetProceduralBody(bool on)
        {
            if (this.RefuseOnClient()) return;
            ApplyProceduralBodyEvent(on);
            _timeline?.ServerProceduralBody(on);
        }

        /// <summary>The procedural flag reaches this peer from the server (<see cref="BodyTimeline"/>), or is set here on it.</summary>
        internal void ApplyProceduralBodyEvent(bool on)
        {
            _proceduralBody = on;
            ApplyProceduralBody();
        }

        /// <summary>Server: the state a joining peer gets with the body's spawn (<see cref="BodyTimeline"/>).</summary>
        internal uint PackedState => _packedSnapshot;
        internal bool ProceduralBodyOn => _proceduralBody;

        /// <summary>The three injury weights in one code, a byte each (left arm, right arm, leg; 0–255 for 0–1).</summary>
        internal uint InjuryCode =>
            Quantize(_injuredArmLeft) | (Quantize(_injuredArmRight) << 8) | (Quantize(_injuredLeg) << 16);

        private static uint Quantize(float weight) => (uint)Mathf.RoundToInt(Mathf.Clamp01(weight) * 255f);

        /// <summary>A body-state event reaches this peer: the packed state, then everything shown from it.</summary>
        internal void ApplyBodyStateEvent(uint packed)
        {
            _packedSnapshot = packed;
            RebuildSnapshot();
        }

        /// <summary>An injury event reaches this peer (<see cref="InjuryCode"/>).</summary>
        internal void ApplyInjuryEvent(uint code)
        {
            _injuredArmLeft = (code & 0xFF) / 255f;
            _injuredArmRight = ((code >> 8) & 0xFF) / 255f;
            _injuredLeg = ((code >> 16) & 0xFF) / 255f;
            RebuildSnapshot();
        }

        /// <summary>Every peer runs it, the server too, so the hit zones follow the body as it is drawn (decision 49).</summary>
        private void ApplyProceduralBody() => ProceduralGameBody.Apply(gameObject, _proceduralBody);

        public override void OnStartNetwork()
        {
            base.OnStartNetwork();
            RebuildSnapshot();
            if (_ragdoll != null)
            {
                _ragdoll.OnKnockdownChanged += HandleRagdollChanged;
                _ragdoll.OnDownedChanged += HandleDownedChanged;
                if (_ragdoll.IsDowned)
                {
                    HandleDownedChanged(true);
                }
            }
        }

        protected override void OnDestroyed()
        {
            base.OnDestroyed();
            if (_ragdoll != null)
            {
                _ragdoll.OnKnockdownChanged -= HandleRagdollChanged;
                _ragdoll.OnDownedChanged -= HandleDownedChanged;
            }
        }

        private void HandleRagdollChanged(bool isKnockedDown)
        {
            if (isKnockedDown)
            {
                ServerLeaveSeat();
                SetBodyState(BodyState.Ragdoll);
            }
            else if (_snapshot.State == BodyState.Ragdoll)
            {
                SetBodyState(_ragdoll != null && _ragdoll.IsDowned ? BodyState.Crawling : BodyState.Locomotion);
            }
        }

        /// <summary>Downed crawls: <see cref="BodyState.Crawling"/> plus the IsCrawling animator bool (HumanCrawl.anim).</summary>
        private void HandleDownedChanged(bool isDowned)
        {
            _snapshot.IsCrawling = isDowned;
            if (isDowned)
            {
                ServerLeaveSeat();
                _staggerTimer = 0f;
                SetBodyState(BodyState.Crawling);
            }
            else if (_snapshot.State == BodyState.Crawling)
            {
                SetBodyState(BodyState.Locomotion);
            }

            PublishSnapshot();
        }

        protected override void OnEnabled()
        {
            base.OnEnabled();
            AddHandle(Coimbra.Services.PlayerLoopEvents.UpdateEvent.AddListener(HandleUpdate));
        }

        private void HandleUpdate(ref Coimbra.Services.Events.EventContext context, in Coimbra.Services.PlayerLoopEvents.UpdateEvent updateEvent)
        {
            if (!IsServerInitialized)
            {
                return;
            }

            // The get-up ended, or the seat went (a broken chair): the body stands where it is.
            if (_seating.ServerTick(Time.deltaTime) && _snapshot.State == BodyState.Seated)
            {
                _snapshot.IsSeated = false;
                SetBodyState(BodyState.Locomotion);
            }

            if (_snapshot.State == BodyState.Staggered)
            {
                _staggerTimer -= Time.deltaTime;
                if (_staggerTimer <= 0f)
                {
                    SetBodyState(_ragdoll != null && _ragdoll.IsDowned ? BodyState.Crawling : BodyState.Locomotion);
                }
            }
        }

        /// <summary>Forward-only gait (ghosts, predicted movement). Equivalent to <see cref="SetLocomotionVelocity"/>(0, speed).</summary>
        public void SetLocomotionSpeed(float speed)
        {
            SetLocomotionVelocity(0f, speed);
        }

        /// <summary>
        /// Body-local locomotion in gait units, replicated so remotes play strafes and backpedals
        /// instead of forward gait. Owner clients coalesce to one RPC per frame, only on change.
        /// </summary>
        public void SetLocomotionVelocity(float velX, float velZ)
        {
            if (IsServerInitialized)
            {
                ServerApplyLocomotionVelocity(velX, velZ);
                return;
            }

            if (IsOwner)
            {
                // The owner's Animator takes VelX/VelZ straight from its controller; the timeline sends these each tick.
                _movementVelX = Mathf.Clamp(velX, -1f, 1f);
                _movementVelZ = Mathf.Clamp(velZ, -1f, 1f);
            }
        }

        /// <summary>The owner's aim, for combat facing and melee connect raycasts; the body's timeline sends it each tick it changes.</summary>
        public void SubmitAim(float aimYaw, float aimPitch)
        {
            if (IsServerInitialized)
            {
                ServerSetAim(aimYaw, aimPitch);
            }
            else if (IsOwner)
            {
                _aimYaw = aimYaw;
                _aimPitch = Mathf.Clamp(aimPitch, -60f, 60f);
            }
        }

        private void ServerSetAim(float aimYaw, float aimPitch)
        {
            _aimYaw = aimYaw;
            _aimPitch = Mathf.Clamp(aimPitch, -60f, 60f);
            ApplyLocalSnapshot();
        }

        /// <summary>The producer's motion now, stamped with <paramref name="tick"/>.</summary>
        internal BodyMotionSample MotionNow(uint tick) => new()
        {
            Tick = tick, AimYaw = _aimYaw, AimPitch = _aimPitch, VelX = _movementVelX, VelZ = _movementVelZ, Intent = _movementIntent,
        };

        /// <summary>Server: an owner's motion, made safe to use (finite, in range, no faster than this body runs); false drops it.</summary>
        internal bool ServerAcceptMotion(in BodyOwnerMotion motion, out BodyMotionSample sample)
        {
            sample = motion.ToSample();
            if (!RpcInput.IsFinite(sample.AimYaw) || !RpcInput.IsFinite(sample.AimPitch)
                || !RpcInput.IsFinite(sample.VelX) || !RpcInput.IsFinite(sample.VelZ))
            {
                return false;
            }

            sample.AimPitch = Mathf.Clamp(sample.AimPitch, -60f, 60f);
            sample.VelX = Mathf.Clamp(sample.VelX, -1f, 1f);
            sample.VelZ = Mathf.Clamp(sample.VelZ, -1f, 1f);
            if (TryGetComponent(out HumanoidLivingController living))
            {
                sample.Intent = MovementIntentCode.Limit(sample.Intent, living.RunSpeed);
            }

            return true;
        }

        /// <summary>
        /// The motion this peer acts on (<see cref="BodyTimeline"/>): the newest on the server, the one at the render tick on a
        /// watcher, the owner's own as it sends it. Rebuilds what is shown from it only when it changed, and on a server that
        /// draws an owner's body from <see cref="ShowMotion"/> not at all.
        /// </summary>
        internal void ApplyMotion(in BodyMotionSample sample)
        {
            bool changed = sample.Intent != _movementIntent || sample.AimYaw != _aimYaw || sample.AimPitch != _aimPitch
                || sample.VelX != _movementVelX || sample.VelZ != _movementVelZ;
            _aimYaw = sample.AimYaw;
            _aimPitch = sample.AimPitch;
            _movementVelX = sample.VelX;
            _movementVelZ = sample.VelZ;
            _movementIntent = sample.Intent;
            if (!changed || _showsTimeline)
            {
                return;
            }

            if (IsServerInitialized)
            {
                ApplyLocalSnapshot();
            }
            else
            {
                RebuildSnapshot();
            }
        }

        /// <summary>Server, for a body an owner drives: draws it with the motion at the render tick; gameplay keeps the newest.</summary>
        internal void ShowMotion(in BodyMotionSample sample)
        {
            bool changed = !_showsTimeline || sample.Intent != _shownMotion.Intent || sample.AimYaw != _shownMotion.AimYaw
                || sample.AimPitch != _shownMotion.AimPitch || sample.VelX != _shownMotion.VelX || sample.VelZ != _shownMotion.VelZ;
            _shownMotion = sample;
            _showsTimeline = true;
            if (changed)
            {
                ApplyLocalSnapshot();
            }
        }

        private void ServerApplyLocomotionVelocity(float velX, float velZ)
        {
            velX = Mathf.Clamp(velX, -1f, 1f);
            velZ = Mathf.Clamp(velZ, -1f, 1f);
            if (Mathf.Abs(_movementVelX - velX) < 0.0001f && Mathf.Abs(_movementVelZ - velZ) < 0.0001f)
            {
                return;
            }

            _movementVelX = velX;
            _movementVelZ = velZ;
            ApplyLocalSnapshot();
        }

        public void SetLocomotionMode(LocomotionMode mode)
        {
            _snapshot.Locomotion = mode;
            _snapshot.IsFloating = mode is LocomotionMode.Floating or LocomotionMode.Hovering;
            PublishSnapshot();
        }

        public void SetLimpSide(LimpSide side)
        {
            _snapshot.LimpSide = side;
            _snapshot.Locomotion = side switch
            {
                LimpSide.Left => LocomotionMode.LimpLeft,
                LimpSide.Right => LocomotionMode.LimpRight,
                _ => _snapshot.Locomotion,
            };
            PublishSnapshot();
        }

        public void SetArmHold(ArmHoldPose hold)
        {
            _snapshot.ArmHold = hold;
            PublishSnapshot();
        }

        public void SetMirrorUpperBody(bool mirror)
        {
            if (_snapshot.MirrorUpperBody == mirror)
            {
                return;
            }

            _snapshot.MirrorUpperBody = mirror;
            PublishSnapshot();
        }

        /// <summary>
        /// The wielded gun's hold: held as a pistol or not, and whether the other hand is off it (a pistol's other hand holding
        /// an item) or the gun is aimed with the one hand (<paramref name="oneHanded"/>: any gun, a hip hold unless it is a
        /// pistol, which then holds it out with its other arm free).
        /// </summary>
        public void SetRangedHold(bool pistolHold, bool offHandBusy, bool oneHanded = false)
        {
            offHandBusy = BodyAnimationSnapshot.OffHandFlag(pistolHold, offHandBusy, oneHanded);
            if (_snapshot.PistolHold == pistolHold && _snapshot.OffHandBusy == offHandBusy)
            {
                return;
            }

            _snapshot.PistolHold = pistolHold;
            _snapshot.OffHandBusy = offHandBusy;
            PublishSnapshot();
        }

        /// <summary>Server: kneels the body for a delayed interaction until cleared.</summary>
        public void SetInteractKneel(bool kneel)
        {
            if (!IsServerInitialized || _snapshot.InteractKneel == kneel)
            {
                return;
            }

            _snapshot.InteractKneel = kneel;
            PublishSnapshot();
        }

        /// <summary>Server: holds the wall-work loop for a construction step until cleared.</summary>
        public void SetInteractWork(bool work)
        {
            if (!IsServerInitialized || _snapshot.InteractWork == work)
            {
                return;
            }

            _snapshot.InteractWork = work;
            PublishSnapshot();
        }

        /// <summary>Server: someone started or stopped dragging this body (M15 Decision 24).</summary>
        public void SetBeingDragged(bool dragged)
        {
            if (!IsServerInitialized || _snapshot.IsBeingDragged == dragged)
            {
                return;
            }

            _snapshot.IsBeingDragged = dragged;
            PublishSnapshot();
        }

        public void SetInjuredArms(float left, float right)
        {
            // Server-set from health: a pure client gets the weights as an event.
            if (!IsServerInitialized)
            {
                return;
            }

            float clampedLeft = Mathf.Clamp01(left);
            float clampedRight = Mathf.Clamp01(right);
            if (Mathf.Approximately(_injuredArmLeft, clampedLeft)
                && Mathf.Approximately(_injuredArmRight, clampedRight))
            {
                return;
            }

            _injuredArmLeft = clampedLeft;
            _injuredArmRight = clampedRight;
            _timeline?.ServerInjury(InjuryCode);
            ApplyLocalSnapshot();
        }

        public void SetInjuredLeg(float injuredLeg)
        {
            if (!IsServerInitialized)
            {
                return;
            }

            float clamped = Mathf.Clamp01(injuredLeg);
            if (Mathf.Approximately(_injuredLeg, clamped))
            {
                return;
            }

            _injuredLeg = clamped;
            _timeline?.ServerInjury(InjuryCode);
            ApplyLocalSnapshot();
        }

        public void SetDragging(bool isDragging)
        {
            _snapshot.IsDragging = isDragging;
            PublishSnapshot();
        }

        /// <summary>
        /// Floating or not; a floating body <paramref name="hovering"/> is under a jetpack's control
        /// (<see cref="LocomotionMode.Hovering"/>) and is shown upright instead of tumbling.
        /// </summary>
        public void SetFloating(bool floating, bool hovering = false)
        {
            LocomotionMode nextLocomotion = floating
                ? (hovering ? LocomotionMode.Hovering : LocomotionMode.Floating)
                : (_snapshot.Locomotion is LocomotionMode.Floating or LocomotionMode.Hovering
                    ? LocomotionMode.Idle
                    : _snapshot.Locomotion);

            if (_snapshot.IsFloating == floating && _snapshot.Locomotion == nextLocomotion)
            {
                return;
            }

            _snapshot.IsFloating = floating;
            _snapshot.Locomotion = nextLocomotion;
            PublishSnapshot();
        }

        /// <summary>
        /// The client chooses combat or peaceful (its intent), and asks for Ranged while it aims a gun; the server grants
        /// Ranged only when its own copy of the inventory wields one (tech-debt P1.6), and otherwise gives Melee.
        /// </summary>
        [ServerRpc]
        public void CmdSetCombatMode(HumanoidCombatMode mode)
        {
            if (mode.IsCombat())
            {
                HumanoidCombatMode wielded = TryGetComponent(out HumanoidBodyStateBridge bridge)
                    ? bridge.ResolveCombatStance()
                    : HumanoidCombatMode.Melee;
                mode = wielded.HarmStance(mode == HumanoidCombatMode.Ranged);
            }

            _snapshot.CombatMode = mode;
            ApplyLocalSnapshot();
        }

        /// <summary>Puts a body no one drives into a stance and an aim (the performance run's crowd).</summary>
        public void ServerSetCombat(HumanoidCombatMode mode, float aimYaw, float aimPitch)
        {
            if (this.RefuseOnClient()) return;
            _aimYaw = aimYaw;
            _aimPitch = Mathf.Clamp(aimPitch, -60f, 60f);
            _snapshot.CombatMode = mode;
            ApplyLocalSnapshot();
        }

        /// <summary>
        /// The owner's predicted one-shot, replicated to everyone else only when <see cref="ClientTriggerRules"/> allows
        /// it. A refused trigger clears the owner's prediction so it doesn't swallow the next real one.
        /// </summary>
        [ServerRpc]
        public void CmdFireTrigger(AnimationTriggerId trigger, byte attackVariant, byte attackWindup)
        {
            if (!ClientTriggerRules.MayClientStart(trigger, GetComponent<IClientTriggerGate>()))
            {
                if (Owner.IsValid)
                {
                    TargetDropPredictedTrigger(Owner);
                }

                return;
            }

            byte variant = (byte)(attackVariant & 0x3);
            byte windup = (byte)(attackWindup & MeleeSwingAnimation.WindupQuantizedMax);
            _snapshot.ActiveTrigger = trigger;
            _snapshot.AttackVariant = variant;
            _snapshot.AttackWindup = windup;
            ApplyLocalSnapshot();
            BumpTrigger(trigger, variant, windup, HitDirectionCode.Unknown, ownerAction: true);
        }

        /// <summary>
        /// Server: the body swings its held item lightly (<see cref="MeleeSwingAnimation.LightSwingVariant"/>), as a Help-intent
        /// tap does (the stun baton's Help stun). Not predicted: every peer, the owner too, plays it when it arrives, with the
        /// hit it shows.
        /// </summary>
        public void ServerPlayLightSwing()
        {
            if (!IsServerInitialized || !CanPerformAction())
            {
                return;
            }

            byte windup = MeleeSwingAnimation.QuantizeWindup(MeleeSwingAnimation.LightSwingWindupSeconds);
            _snapshot.ActiveTrigger = AnimationTriggerId.AttackSwing;
            _snapshot.AttackVariant = MeleeSwingAnimation.LightSwingVariant;
            _snapshot.AttackWindup = windup;
            ApplyLocalSnapshot();
            BumpTrigger(AnimationTriggerId.AttackSwing, MeleeSwingAnimation.LightSwingVariant, windup, HitDirectionCode.Unknown);
        }

        [TargetRpc]
        private void TargetDropPredictedTrigger(NetworkConnection conn)
        {
            if (TryGetComponent(out AnimationOrchestrator orchestrator))
            {
                orchestrator.DropOwnerPrediction();
            }
        }

        /// <summary>Server: sits down on <paramref name="seat"/> when the rules let it (the seat's Sit).</summary>
        public void ServerTrySit(ISeat seat)
        {
            if (IsServerInitialized && _seating.ServerTrySit(seat, _snapshot.State))
            {
                _snapshot.IsSeated = true;
                SetBodyState(BodyState.Seated);
            }
        }

        /// <summary>Server: starts getting up; the body stands once the get-up has played (<see cref="BodySeating.ServerTick"/>).</summary>
        public void ServerTryStand()
        {
            if (IsServerInitialized)
            {
                _seating.ServerTryStand();
            }
        }

        /// <summary>Server: the body steps out of its seat at once, standing beside it (dragged out of a booth).</summary>
        public void ServerGetOutOfSeat()
        {
            if (!IsServerInitialized || _seating.Seat == null)
            {
                return;
            }

            _seating.ServerLeaveToExit();
            _snapshot.IsSeated = false;
            if (_snapshot.State == BodyState.Seated)
            {
                SetBodyState(BodyState.Locomotion);
            }
        }

        /// <summary>Server: knocked down or Downed, the body falls out of its seat (owner, 2026-12-15).</summary>
        private void ServerLeaveSeat()
        {
            if (IsServerInitialized && _seating.Seat != null)
            {
                _seating.ServerLeave();
                _snapshot.IsSeated = false;
            }
        }

        /// <summary>The owner, while its body can't move: the seated controls (a move key turns the seat, holding run stands up).</summary>
        public void OwnerSeatedInput(Vector3 worldMove, bool runHeld, float deltaTime)
        {
            if (IsOwner && _snapshot.State == BodyState.Seated)
            {
                _seating.OwnerInput(worldMove, runHeld, deltaTime);
            }
        }

        internal void RequestStand()
        {
            if (IsServerInitialized)
            {
                ServerTryStand();
            }
            else
            {
                CmdStandFromSeat();
            }
        }

        [ServerRpc]
        private void CmdStandFromSeat() => ServerTryStand();

        public void ApplyStagger(float duration = -1f, Vector3? hitFrom = null, bool struck = false)
        {
            if (this.RefuseOnClient()) return;
            _staggerTimer = duration > 0f ? duration : _staggerDuration;
            byte hitDirection = HitDirectionFrom(hitFrom);
            _snapshot.ActiveTrigger = AnimationTriggerId.Flinch;
            _snapshot.AttackVariant = 3;
            if (_snapshot.State != BodyState.Staggered)
            {
                ServerGetOutOfSeat(); // It ends on their feet, so nobody staggers sitting down.
                _previousBodyState = _snapshot.State;
                _snapshot.State = BodyState.Staggered;
                ApplyLocalSnapshot();
                BumpTrigger(AnimationTriggerId.Flinch, 3, FlinchCode(struck), hitDirection);
                OnBodyStateChanged?.Invoke(_previousBodyState, BodyState.Staggered);
                OnCapabilitiesChanged?.Invoke(Capabilities);
            }
            else
            {
                ApplyLocalSnapshot();
                BumpTrigger(AnimationTriggerId.Flinch, 3, FlinchCode(struck), hitDirection);
            }
        }

        /// <summary>
        /// Server: the body jolts (additive Flinch) without leaving its state, so nothing it is doing is cancelled
        /// (combat.md §5). <paramref name="strength"/> 0–3 scales the jolt.
        /// </summary>
        public void ApplyFlinch(byte strength, Vector3? hitFrom = null, bool struck = false)
        {
            if (this.RefuseOnClient()) return;
            byte hitDirection = HitDirectionFrom(hitFrom);
            byte variant = (byte)(strength & 0x3);
            _snapshot.ActiveTrigger = AnimationTriggerId.Flinch;
            _snapshot.AttackVariant = variant;
            ApplyLocalSnapshot();
            BumpTrigger(AnimationTriggerId.Flinch, variant, FlinchCode(struck), hitDirection);
        }

        /// <summary>Server: the body shows a hug, a pat or a shake (<see cref="TouchCode"/>) or a thrown item's hit; nothing it does is cut off.</summary>
        public void ServerTouch(byte code, Vector3 from, byte strength = 0) => BumpTrigger(AnimationTriggerId.Flinch, strength, code, HitDirectionFrom(from));

        private static byte FlinchCode(bool struck) => struck ? MeleeSwingAnimation.StruckFlinchCode : (byte)0;

        private byte HitDirectionFrom(Vector3? hitFrom) => hitFrom.HasValue
            ? HitDirectionCode.Encode(transform.position, transform.rotation, hitFrom.Value)
            : HitDirectionCode.Unknown;

        public bool CanPerformAction()
        {
            return Capabilities.CanUseHands && _snapshot.State != BodyState.Staggered;
        }

        private void SetBodyState(BodyState newState)
        {
            if (_snapshot.State == newState)
            {
                return;
            }

            _previousBodyState = _snapshot.State;
            _snapshot.State = newState;
            PublishSnapshot();
            OnBodyStateChanged?.Invoke(_previousBodyState, newState);
            OnCapabilitiesChanged?.Invoke(Capabilities);
        }

        private void PublishSnapshot()
        {
            if (IsServerInitialized)
            {
                ApplyLocalSnapshot();
                return;
            }

            // Owner prediction: apply locally so Floating / gait bools hit the Animator
            // before the server's body-state event comes back (PublishSnapshot used to no-op on clients).
            if (IsOwner)
            {
                ApplyOwnerSnapshot();
            }
        }

        /// <summary>Server: shows the snapshot here and sends the packed state when it changed.</summary>
        private void ApplyLocalSnapshot()
        {
            if (this.RefuseOnClient()) return;
            ApplyOwnerSnapshot();
            uint packed = _snapshot.Pack();
            if (packed != _packedSnapshot)
            {
                _timeline?.ServerBodyState(packed);
                ApplyBodyStateEvent(packed);
            }
        }

        private void ApplyOwnerSnapshot()
        {
            // BodyStateBridge limp updates call PublishSnapshot every frame; skip posing while collapsed/dead.
            if (TryGetComponent(out Ragdoll ragdoll)
                && ragdoll.Presentation.IsRagdolled())
            {
                return;
            }

            BodyMotionSample shown = _showsTimeline ? _shownMotion : MotionNow(0);
            _snapshot.MovementVelX = shown.VelX;
            _snapshot.MovementVelZ = shown.VelZ;
            _snapshot.MovementSpeed = Mathf.Sqrt((shown.VelX * shown.VelX) + (shown.VelZ * shown.VelZ));
            _snapshot.AimYaw = shown.AimYaw;
            _snapshot.AimPitch = shown.AimPitch;
            _snapshot.InjuredArmLeft = _injuredArmLeft;
            _snapshot.InjuredArmRight = _injuredArmRight;
            _snapshot.InjuredLeg = _injuredLeg;
            _orchestrator?.ApplySnapshot(_snapshot);
            OnSnapshotChanged?.Invoke(_snapshot);
        }

        private void RebuildSnapshot()
        {
            BodyMotionSample shown = _showsTimeline ? _shownMotion : MotionNow(0);
            _snapshot = BodyAnimationSnapshot.Unpack(
                _packedSnapshot,
                shown.AimYaw,
                shown.AimPitch,
                shown.VelX,
                shown.VelZ,
                _injuredArmLeft,
                _injuredArmRight,
                _injuredLeg);
            // The one-shot comes from its own event, never from a packed snapshot that may not have caught up with it.
            _snapshot.ActiveTrigger = TriggerCode.Trigger(_trigger);
            _snapshot.AttackVariant = TriggerCode.Variant(_trigger);
            _snapshot.AttackWindup = TriggerCode.Windup(_trigger);

            if (TryGetComponent(out Ragdoll ragdoll)
                && ragdoll.Presentation.IsRagdolled())
            {
                OnCapabilitiesChanged?.Invoke(Capabilities);
                return;
            }

            _orchestrator?.ApplySnapshot(_snapshot);
            OnSnapshotChanged?.Invoke(_snapshot);
            OnCapabilitiesChanged?.Invoke(Capabilities);
        }

        /// <summary>
        /// Server: the next one-shot with its hit direction, as one event on the body's timeline. Takes the
        /// trigger as given: <see cref="_snapshot"/> is rebuilt from the replicated state, so it may hold the previous one.
        /// </summary>
        private void BumpTrigger(AnimationTriggerId trigger, byte variant, byte windup, byte hitDirection, bool ownerAction = false)
        {
            if (this.RefuseOnClient()) return;
            _timeline?.ServerOneShot(TriggerCode.Encode(trigger, variant, windup), hitDirection, ownerAction);
        }

        /// <summary>
        /// A one-shot event reaches this peer at its tick: the trigger and its hit direction take effect together, and it
        /// plays once. A ragdoll doesn't play it, then or after it stands up.
        /// </summary>
        internal void ApplyOneShot(uint trigger, byte hitDirection)
        {
            _hitDirection = hitDirection;
            _trigger = trigger;
            OneShotsApplied = unchecked((byte)(OneShotsApplied + 1));
            RebuildSnapshot();
            if (_ragdoll == null || !_ragdoll.Presentation.IsRagdolled())
            {
                _orchestrator?.PlayOneShot(_snapshot);
            }
        }
    }
}
