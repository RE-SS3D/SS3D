using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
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

        [SyncVar(OnChange = nameof(SyncFloat))]
        private float _aimYaw;

        [SyncVar(OnChange = nameof(SyncFloat))]
        private float _aimPitch;

        /// <summary>Synced combat aim yaw (degrees). Used for melee connect-frame raycasts.</summary>
        public float AimYaw => _aimYaw;

        /// <summary>Synced combat aim pitch (degrees). Used for melee connect-frame raycasts.</summary>
        public float AimPitch => _aimPitch;

        /// <summary>Body-local strafe axis in gait units (walk 0.3, run 1.0); drives remote VelX.</summary>
        [SyncVar(OnChange = nameof(SyncFloat))]
        private float _movementVelX;

        /// <summary>Body-local forward axis in gait units (negative = backpedal); drives remote VelZ.</summary>
        [SyncVar(OnChange = nameof(SyncFloat))]
        private float _movementVelZ;

        /// <summary>Injury weights, server-set from health and sent as one event (<see cref="InjuryCode"/>).</summary>
        private float _injuredArmLeft, _injuredArmRight, _injuredLeg;

        /// <summary>Where the last flinch or stagger came from (<see cref="HitDirectionCode"/>), from the event it came with.</summary>
        private byte _hitDirection;

        /// <summary>The latest one-shot and its sequence together (<see cref="TriggerCode"/>), from its event.</summary>
        private uint _trigger;

        /// <summary>
        /// The procedural body draws this humanoid on every peer, over the Animator that keeps evaluating underneath
        /// (procedural humanoid animation effort, Phase 5, decision 50). Server-set: the <c>procedural</c> console command, or
        /// <see cref="ProceduralAnimationSettings.OnByDefault"/> for every body that spawns.
        /// </summary>
        private bool _proceduralBody;

        /// <summary>The owner's movement input (<see cref="MovementIntentCode"/>), for the other peers' procedural bodies.</summary>
        [SyncVar(OnChange = nameof(SyncMovementIntent))]
        private ushort _movementIntent = MovementIntentCode.None;
        /// <summary>The input peers act on now: the replicated one, once the body shown has moved up to it.</summary>
        private ushort _shownIntent = MovementIntentCode.None;
        private float _showIntentAt;
        private ushort _sentOwnerIntent = MovementIntentCode.None;
        private uint _intentSentTick;
        /// <summary>How far behind the replicated state a peer shows the transform: its interpolation, one tick.</summary>
        private const float InterpolationSeconds = 1f / 30f;

        [SerializeField] private float _staggerDuration = 0.3f;
        [SerializeField] private float _seatProximityDistance = 0.5f;
        [SerializeField] private float _seatFacingAngle = 45f;

        private BodyAnimationSnapshot _snapshot = BodyAnimationSnapshot.Default;
        private BodyState _previousBodyState = BodyState.Locomotion;
        private float _staggerTimer;
        private Transform _seatAnchor;
        private AnimationOrchestrator _orchestrator;
        private Ragdoll _ragdoll;
        private BodyTimeline _timeline;

        /// <summary>Owner-side coalescing: controllers publish locomotion several times a frame; send one RPC per change.</summary>
        private Vector2 _pendingOwnerVelocity;
        private Vector2 _sentOwnerVelocity = new(float.NaN, float.NaN);
        private Vector2 _sentOwnerAim = new(float.NaN, float.NaN);
        private const float LocomotionSendEpsilon = 0.01f;
        private const float AimSendEpsilonDegrees = 0.1f;

        public BodyAnimationSnapshot Snapshot => _snapshot;
        public BodyCapabilities Capabilities => BodyCapabilities.ForState(_snapshot.State);
        public HumanoidCombatMode CombatMode => _snapshot.CombatMode;
        public byte TriggerSequence => TriggerCode.Sequence(_trigger);

        /// <summary>Where the last flinch or stagger came from, relative to the body (<see cref="HitDirectionCode"/>; 0: unknown).</summary>
        public byte HitDirection => _hitDirection;

        /// <summary>The procedural body draws this humanoid (see <see cref="ServerSetProceduralBody"/>).</summary>
        public bool ProceduralBody => _proceduralBody;

        /// <summary>
        /// Where the owner's input means this body to go, planar world m/s, timed to the transform this peer shows; false for
        /// a body no one drives.
        /// </summary>
        public bool TryGetMovementIntent(out Vector3 velocity)
        {
            if (_shownIntent != _movementIntent && Time.time >= _showIntentAt)
            {
                _shownIntent = _movementIntent;
            }

            return MovementIntentCode.TryDecode(_shownIntent, out velocity);
        }

        /// <summary>
        /// The owner: sends its input to the other peers when it changes (<paramref name="driven"/> false: none). A client
        /// sends at most once a network tick; a later frame sends what the input says by then.
        /// </summary>
        public void SubmitMovementIntent(bool driven, Vector3 velocity)
        {
            if (!IsOwner)
            {
                return;
            }

            ushort code = driven ? MovementIntentCode.Encode(velocity) : MovementIntentCode.None;
            if (code == _sentOwnerIntent || (!IsServer && TimeManager.LocalTick == _intentSentTick))
            {
                return;
            }

            _sentOwnerIntent = code;
            _intentSentTick = TimeManager.LocalTick;
            if (IsServer)
            {
                _movementIntent = code;
            }
            else
            {
                CmdSetMovementIntent(code);
            }
        }

        /// <summary>No faster than this body runs, whatever the client says: the intent poses the server's body too.</summary>
        [ServerRpc]
        private void CmdSetMovementIntent(ushort code) => _movementIntent =
            TryGetComponent(out HumanoidLivingController living) ? MovementIntentCode.Limit(code, living.RunSpeed) : code;

        private void SyncMovementIntent(ushort previous, ushort next, bool asServer) => _showIntentAt = Time.time + InterpolationSeconds;

        /// <summary>Whoever drove the body no longer does: it means to stand until a new owner says otherwise.</summary>
        public override void OnOwnershipServer(NetworkConnection previousOwner)
        {
            base.OnOwnershipServer(previousOwner);
            _movementIntent = MovementIntentCode.None;
        }

        public override void OnOwnershipClient(NetworkConnection previousOwner)
        {
            base.OnOwnershipClient(previousOwner);
            // The server forgot the intent with the change of owner: send it afresh.
            _sentOwnerIntent = MovementIntentCode.None;
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _orchestrator = GetComponent<AnimationOrchestrator>();
            _ragdoll = GetComponent<Ragdoll>();
            _timeline = GetComponent<BodyTimeline>();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            ProceduralAnimationSettings settings = Coimbra.ScriptableSettings.GetOrFind<ProceduralAnimationSettings>();
            if (settings != null && settings.OnByDefault)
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
        [Server]
        public void ServerSetProceduralBody(bool on)
        {
            ApplyProceduralBodyEvent(on);
            _timeline.ServerProceduralBody(on);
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
            RebuildSnapshotFromSyncVars();
        }

        /// <summary>An injury event reaches this peer (<see cref="InjuryCode"/>).</summary>
        internal void ApplyInjuryEvent(uint code)
        {
            _injuredArmLeft = (code & 0xFF) / 255f;
            _injuredArmRight = ((code >> 8) & 0xFF) / 255f;
            _injuredLeg = ((code >> 16) & 0xFF) / 255f;
            RebuildSnapshotFromSyncVars();
        }

        /// <summary>Every peer runs it, the server too, so the hit zones follow the body as it is drawn (decision 49).</summary>
        private void ApplyProceduralBody() => ProceduralGameBody.Apply(gameObject, _proceduralBody);

        public override void OnStartNetwork()
        {
            base.OnStartNetwork();
            RebuildSnapshotFromSyncVars();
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
            if (!IsServer)
            {
                if (IsOwner)
                {
                    FlushOwnerLocomotion();
                }

                return;
            }

            // The seat was destroyed under us (a broken chair): get up where we are. Unity-null, not unset.
            if (_snapshot.State == BodyState.Seated && !ReferenceEquals(_seatAnchor, null) && _seatAnchor == null)
            {
                _snapshot.IsSeated = false;
                _seatAnchor = null;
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
            if (IsServer)
            {
                ServerApplyLocomotionVelocity(velX, velZ);
                return;
            }

            if (IsOwner)
            {
                // SyncVar is server-authoritative; do not apply snapshot locally here.
                // AnimationOrchestrator drives VelX/VelZ immediately on the owner.
                _pendingOwnerVelocity = new Vector2(velX, velZ);
            }
        }

        /// <summary>
        /// Owner aim for combat facing and melee connect raycasts. Skips the RPC while the aim is
        /// unchanged (it used to send every frame in combat mode).
        /// </summary>
        public void SubmitAim(float aimYaw, float aimPitch)
        {
            if (!float.IsNaN(_sentOwnerAim.x)
                && Mathf.Abs(Mathf.DeltaAngle(_sentOwnerAim.x, aimYaw)) < AimSendEpsilonDegrees
                && Mathf.Abs(_sentOwnerAim.y - aimPitch) < AimSendEpsilonDegrees)
            {
                return;
            }

            _sentOwnerAim = new Vector2(aimYaw, aimPitch);
            CmdSetAim(aimYaw, aimPitch);
        }

        private void FlushOwnerLocomotion()
        {
            if (!float.IsNaN(_sentOwnerVelocity.x)
                && Mathf.Abs(_pendingOwnerVelocity.x - _sentOwnerVelocity.x) < LocomotionSendEpsilon
                && Mathf.Abs(_pendingOwnerVelocity.y - _sentOwnerVelocity.y) < LocomotionSendEpsilon)
            {
                return;
            }

            _sentOwnerVelocity = _pendingOwnerVelocity;
            CmdSetLocomotionVelocity(_pendingOwnerVelocity.x, _pendingOwnerVelocity.y);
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
            _snapshot.IsFloating = mode == LocomotionMode.Floating;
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

        public void SetRangedHold(bool pistolHold, bool offHandBusy)
        {
            offHandBusy &= pistolHold;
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
            if (!IsServer || _snapshot.InteractKneel == kneel)
            {
                return;
            }

            _snapshot.InteractKneel = kneel;
            PublishSnapshot();
        }

        /// <summary>Server: holds the wall-work loop for a construction step until cleared.</summary>
        public void SetInteractWork(bool work)
        {
            if (!IsServer || _snapshot.InteractWork == work)
            {
                return;
            }

            _snapshot.InteractWork = work;
            PublishSnapshot();
        }

        /// <summary>Server: someone started or stopped dragging this body (M15 Decision 24).</summary>
        public void SetBeingDragged(bool dragged)
        {
            if (!IsServer || _snapshot.IsBeingDragged == dragged)
            {
                return;
            }

            _snapshot.IsBeingDragged = dragged;
            PublishSnapshot();
        }

        public void SetInjuredArms(float left, float right)
        {
            // SyncVars are server-authoritative. Assigning on a pure client spam-logs
            // FishNet "Cannot complete operation as server when server is not active."
            if (!IsServer)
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
            _timeline.ServerInjury(InjuryCode);
            ApplyLocalSnapshot();
        }

        public void SetInjuredLeg(float injuredLeg)
        {
            if (!IsServer)
            {
                return;
            }

            float clamped = Mathf.Clamp01(injuredLeg);
            if (Mathf.Approximately(_injuredLeg, clamped))
            {
                return;
            }

            _injuredLeg = clamped;
            _timeline.ServerInjury(InjuryCode);
            ApplyLocalSnapshot();
        }

        public void SetDragging(bool isDragging)
        {
            _snapshot.IsDragging = isDragging;
            PublishSnapshot();
        }

        public void SetFloating(bool floating)
        {
            LocomotionMode nextLocomotion = floating
                ? LocomotionMode.Floating
                : (_snapshot.Locomotion == LocomotionMode.Floating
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

        [ServerRpc]
        private void CmdSetLocomotionVelocity(float velX, float velZ)
        {
            if (!RpcInput.IsFinite(velX) || !RpcInput.IsFinite(velZ))
            {
                return;
            }

            ServerApplyLocomotionVelocity(velX, velZ);
        }

        /// <summary>
        /// The client chooses combat or peaceful (its intent); the server picks melee or ranged from its own copy of the
        /// inventory (tech-debt P1.6).
        /// </summary>
        [ServerRpc]
        public void CmdSetCombatMode(HumanoidCombatMode mode)
        {
            if (mode.IsCombat())
            {
                mode = TryGetComponent(out HumanoidBodyStateBridge bridge)
                    ? bridge.ResolveCombatStance()
                    : HumanoidCombatMode.Melee;
            }

            _snapshot.CombatMode = mode;
            ApplyLocalSnapshot();
        }

        /// <summary>Puts a body no one drives into a stance and an aim (the performance run's crowd).</summary>
        [Server]
        public void ServerSetCombat(HumanoidCombatMode mode, float aimYaw, float aimPitch)
        {
            _aimYaw = aimYaw;
            _aimPitch = Mathf.Clamp(aimPitch, -60f, 60f);
            _snapshot.CombatMode = mode;
            ApplyLocalSnapshot();
        }

        [ServerRpc]
        public void CmdSetAimYaw(float aimYaw)
        {
            if (!RpcInput.IsFinite(aimYaw))
            {
                return;
            }

            _aimYaw = aimYaw;
            ApplyLocalSnapshot();
        }

        [ServerRpc]
        public void CmdSetAim(float aimYaw, float aimPitch)
        {
            if (!RpcInput.IsFinite(aimYaw) || !RpcInput.IsFinite(aimPitch))
            {
                return;
            }

            _aimYaw = aimYaw;
            _aimPitch = Mathf.Clamp(aimPitch, -60f, 60f);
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
            BumpTrigger(trigger, variant, windup, HitDirectionCode.Unknown);
        }

        [TargetRpc]
        private void TargetDropPredictedTrigger(NetworkConnection conn)
        {
            if (TryGetComponent(out AnimationOrchestrator orchestrator))
            {
                orchestrator.DropOwnerPrediction();
            }
        }

        [ServerRpc]
        public void CmdTrySit(NetworkObject seatAnchorObject)
        {
            if (seatAnchorObject == null)
            {
                return;
            }

            SeatAnchor anchor = seatAnchorObject.GetComponent<SeatAnchor>();
            if (anchor == null || !CanSitAt(anchor))
            {
                return;
            }

            _seatAnchor = anchor.SitTransform;
            _snapshot.IsSeated = true;
            SetBodyState(BodyState.Seated);
            SnapToSeat(_seatAnchor);
        }

        [ServerRpc]
        public void CmdTryStand()
        {
            if (_snapshot.State != BodyState.Seated)
            {
                return;
            }

            Vector3 exitPosition = FindSeatExitPosition();
            transform.position = exitPosition;
            _snapshot.IsSeated = false;
            _seatAnchor = null;
            SetBodyState(BodyState.Locomotion);
        }

        [Server]
        public void ApplyStagger(float duration = -1f, Vector3? hitFrom = null)
        {
            _staggerTimer = duration > 0f ? duration : _staggerDuration;
            byte hitDirection = HitDirectionFrom(hitFrom);
            _snapshot.ActiveTrigger = AnimationTriggerId.Flinch;
            _snapshot.AttackVariant = 3;
            if (_snapshot.State != BodyState.Staggered)
            {
                _previousBodyState = _snapshot.State;
                _snapshot.State = BodyState.Staggered;
                ApplyLocalSnapshot();
                BumpTrigger(AnimationTriggerId.Flinch, 3, 0, hitDirection);
                OnBodyStateChanged?.Invoke(_previousBodyState, BodyState.Staggered);
                OnCapabilitiesChanged?.Invoke(Capabilities);
            }
            else
            {
                ApplyLocalSnapshot();
                BumpTrigger(AnimationTriggerId.Flinch, 3, 0, hitDirection);
            }
        }

        /// <summary>
        /// Server: the body jolts (additive Flinch) without leaving its state, so nothing it is doing is cancelled
        /// (combat.md §5). <paramref name="strength"/> 0–3 scales the jolt.
        /// </summary>
        [Server]
        public void ApplyFlinch(byte strength, Vector3? hitFrom = null)
        {
            byte hitDirection = HitDirectionFrom(hitFrom);
            byte variant = (byte)(strength & 0x3);
            _snapshot.ActiveTrigger = AnimationTriggerId.Flinch;
            _snapshot.AttackVariant = variant;
            ApplyLocalSnapshot();
            BumpTrigger(AnimationTriggerId.Flinch, variant, 0, hitDirection);
        }

        private byte HitDirectionFrom(Vector3? hitFrom) => hitFrom.HasValue
            ? HitDirectionCode.Encode(transform.position, transform.rotation, hitFrom.Value)
            : HitDirectionCode.Unknown;

        public bool CanPerformAction()
        {
            return Capabilities.CanUseHands && _snapshot.State != BodyState.Staggered;
        }

        private bool CanSitAt(SeatAnchor anchor)
        {
            if (_snapshot.State != BodyState.Locomotion)
            {
                return false;
            }

            Vector3 toSeat = anchor.SitTransform.position - transform.position;
            toSeat.y = 0f;
            if (toSeat.magnitude > _seatProximityDistance)
            {
                return false;
            }

            Vector3 seatForward = anchor.SitTransform.forward;
            seatForward.y = 0f;
            float angle = Vector3.Angle(transform.forward, seatForward);
            return angle <= _seatFacingAngle;
        }

        private void SnapToSeat(Transform anchor)
        {
            transform.position = anchor.position;
            transform.rotation = Quaternion.LookRotation(anchor.forward, Vector3.up);
        }

        private Vector3 FindSeatExitPosition()
        {
            if (_seatAnchor == null)
            {
                return transform.position;
            }

            Vector3[] offsets =
            {
                _seatAnchor.forward * 0.6f,
                -_seatAnchor.right * 0.6f,
                _seatAnchor.right * 0.6f,
                -_seatAnchor.forward * 0.6f,
            };

            foreach (Vector3 offset in offsets)
            {
                Vector3 candidate = _seatAnchor.position + offset;
                if (!Physics.CheckSphere(candidate, 0.25f, StationBounds.WithoutCeiling(~0), QueryTriggerInteraction.Ignore))
                {
                    return candidate;
                }
            }

            return _seatAnchor.position + Vector3.up * 0.5f;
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
            if (IsServer)
            {
                ApplyLocalSnapshot();
                return;
            }

            // Owner prediction: apply locally so Floating / gait bools hit the Animator
            // before the server SyncVar round-trip (PublishSnapshot used to no-op on clients).
            if (IsOwner)
            {
                ApplyOwnerSnapshot();
            }
        }

        /// <summary>Server: shows the snapshot here and sends the packed state when it changed.</summary>
        [Server]
        private void ApplyLocalSnapshot()
        {
            ApplyOwnerSnapshot();
            uint packed = _snapshot.Pack();
            if (packed != _packedSnapshot)
            {
                _timeline.ServerBodyState(packed);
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

            _snapshot.MovementVelX = _movementVelX;
            _snapshot.MovementVelZ = _movementVelZ;
            _snapshot.MovementSpeed = Mathf.Sqrt(_movementVelX * _movementVelX + _movementVelZ * _movementVelZ);
            _snapshot.AimYaw = _aimYaw;
            _snapshot.AimPitch = _aimPitch;
            _snapshot.InjuredArmLeft = _injuredArmLeft;
            _snapshot.InjuredArmRight = _injuredArmRight;
            _snapshot.InjuredLeg = _injuredLeg;
            _orchestrator?.ApplySnapshot(_snapshot);
            OnSnapshotChanged?.Invoke(_snapshot);
        }

        private void RebuildSnapshotFromSyncVars()
        {
            _snapshot = BodyAnimationSnapshot.Unpack(
                _packedSnapshot,
                _aimYaw,
                _aimPitch,
                _movementVelX,
                _movementVelZ,
                _injuredArmLeft,
                _injuredArmRight,
                _injuredLeg);
            // The one-shot comes with its sequence, never from a packed snapshot that may not have caught up with it.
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

        /// <summary>Any of the float SyncVars changed: the snapshot is rebuilt from all of them.</summary>
        private void SyncFloat(float prev, float next, bool asServer)
        {
            if (Mathf.Approximately(prev, next)) return;
            RebuildSnapshotFromSyncVars();
        }

        /// <summary>
        /// Server: the next one-shot with its sequence and hit direction, as one event on the body's timeline. Takes the
        /// trigger as given: <see cref="_snapshot"/> is rebuilt from the replicated state, so it may hold the previous one.
        /// </summary>
        [Server]
        private void BumpTrigger(AnimationTriggerId trigger, byte variant, byte windup, byte hitDirection) =>
            _timeline.ServerOneShot(TriggerCode.Next(_trigger, trigger, variant, windup), hitDirection);

        /// <summary>A one-shot event reaches this peer at its tick: the trigger and its hit direction take effect together.</summary>
        internal void ApplyOneShot(uint trigger, byte hitDirection)
        {
            _hitDirection = hitDirection;
            _trigger = trigger;
            RebuildSnapshotFromSyncVars();
        }
    }
}
