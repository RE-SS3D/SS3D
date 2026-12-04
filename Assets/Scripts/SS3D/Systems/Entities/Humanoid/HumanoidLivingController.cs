using Coimbra.Services.Events;
using Coimbra.Services.PlayerLoopEvents;
using FishNet.Connection;
using SS3D.Core;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Health;
using SS3D.Systems.Stamina;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Controls the movement for living biped characters that use the same armature
    /// as the human model uses.
    /// </summary>
    [RequireComponent(typeof(AnimationOrchestrator))]
    [RequireComponent(typeof(CharacterController))]
    [RequireComponent(typeof(Animator))]
    public partial class HumanoidLivingController : HumanoidController
    {

        [Header("Components")]
        [SerializeField] private CharacterController _characterController;
        [SerializeField] private StaminaController _staminaController;
        private EvaGearController _evaGear;
        private HumanHealthController _healthController;

        /// <summary>Seconds to run speed that <see cref="WalkAcceleration"/> is measured over.</summary>
        private const float TractionRampTime = 0.1f;

        /// <summary>
        /// True while this body drags something. Read from the replicated dragger on the target (<see cref="DragRegistry"/>),
        /// so it holds on a remote client too, and a drag that ends any other way (the object blows up, is deleted or the
        /// server lets go) frees the body to turn again (#1535).
        /// </summary>
        public bool IsDragging => DragRegistry.TryGetTarget(NetworkObject, out _);

        /// <summary>What this body drags, or null.</summary>
        public IDragTarget DragTarget => DragRegistry.TryGetTarget(NetworkObject, out object target) ? target as IDragTarget : null;

        /// <summary>Let go of whatever this body drags: Drop on the dragging hand, or a click on its badge (Decision 10).</summary>
        [FishNet.Object.ServerRpc]
        public void CmdReleaseDrag()
        {
            DragTarget?.ServerSetDrag(false, transform);
        }

        /// <summary>Exhausted bodies move slower; feet slow by the same factor (ExertionPenalty is a SyncVar, so remotes match).</summary>
        public override float LocomotionPlaybackRate => GearSpeedFactor * (_staminaController != null
            ? SprintExertion.MovementSpeedFactor(_staminaController.ExertionPenalty)
            : 1f);

        /// <summary>
        /// The run toggle survives, so sprinting returns when the boots let go (armor.md §3) or the drag ends: a drag
        /// goes at walk speed (M15 Decision 11).
        /// </summary>
        public override bool IsRunning => RunsWith(base.IsRunning);

        /// <summary>Whether the body runs with the run toggle at <paramref name="toggle"/>: boots, health and a drag can stop it.</summary>
        private bool RunsWith(bool toggle) => toggle && (_evaGear == null || !_evaGear.MagbootsAnchored)
            && (_healthController == null || _healthController.Snapshot.CanSprint) && !IsDragging;

        /// <summary>World speed scale from worn gear. Reads synced state, because movement is owner-side.</summary>
        public float GearSpeedFactor => _evaGear != null ? _evaGear.MovementSpeedFactor : 1f;

        /// <summary>
        /// What the movement step carries from tick to tick (<see cref="BodyMoveStep"/>), the coast while floating included.
        /// The root is the step's pose only during a tick: between ticks <see cref="_rootSmoother"/> draws it eased.
        /// </summary>
        private BodyMoveState _move = new() { MovedShare = 1f };
        private readonly BodyRootSmoother _rootSmoother = new();

        /// <summary>Planar coast velocity while floating; read by wind (<see cref="ZeroGravityRules.FloatingWindImpulse"/>).</summary>
        public Vector3 CoastVelocity => _move.CoastVelocity;

        /// <summary>The owner steps once per tick (body network state Phase 4, P4.1).</summary>
        public override float StepDeltaTime => TimeManager != null ? (float)TimeManager.TickDelta : Time.deltaTime;

        /// <summary>Peaceful walk speed: the traction cap and the braking reference (Decision 4).</summary>
        public float WalkSpeed => _movementSpeed * WalkAnimatorValue;

        /// <summary>Peaceful run speed: no impulse pushes a coast past it (Decision 6).</summary>
        public float RunSpeed => _movementSpeed * RunAnimatorValue * _peacefulRunSpeedFactor;

        /// <summary>
        /// Walking acceleration, which traction is a share of (M15 Decision 34): run speed gained in
        /// <see cref="TractionRampTime"/>. Walking eases with <see cref="MovementInertia"/>; traction keeps the value it was
        /// tuned at.
        /// </summary>
        public float WalkAcceleration => _movementSpeed * RunAnimatorValue / TractionRampTime;

        /// <summary>
        /// The single writer of outside pushes into the coast (Decision 19): wind, a throw's recoil, a ragdoll's drift.
        /// Owner-side, because living movement is owner-driven. Only lands while floating: on the deck the next
        /// supported frame clears the coast.
        /// </summary>
        public void AddCoastImpulse(Vector3 impulse)
        {
            _move.CoastVelocity = ZeroGravityRules.AddImpulse(_move.CoastVelocity, impulse, RunSpeed);
        }

        private bool HasStructureInReach() => ZeroGravityReach.IsStructureInReach(
            transform.position + Vector3.up * (_characterController != null ? _characterController.height * 0.5f : 0.9f));

        /// <summary>
        /// Last frame's planar locomotion velocity while standing on support. A pure client never
        /// sees <see cref="HumanoidSupportState.Unsupported"/> (its AOI cannot prove open space), so
        /// when the server flips the Floating SyncVar first this is the velocity the body coasts with.
        /// </summary>
        private Vector3 _lastGroundedVelocity;

        public override void OnStartClient()
        {
            base.OnStartClient();
            _healthController = GetComponent<HumanHealthController>();
            _evaGear = GetComponent<EvaGearController>();
            ApplyCharacterControllerOwnership();
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            AddHandle(PreLateUpdateEvent.AddListener(HandleDraw));
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            ResetMove();
        }

        protected override void OnThrowFacingStarted() => _move.ThrowTurnRate = 0f;

        /// <summary>Stops the movement dead, as a collapse does; the coast and the moved share carry on.</summary>
        private void ResetMove()
        {
            _move.Movement = Vector3.zero;
            _move.Inertia = default;
            _move.ThrowTurnRate = 0f;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            ApplyCharacterControllerOwnership();
        }

        public override void OnOwnershipClient(NetworkConnection prevOwner)
        {
            base.OnOwnershipClient(prevOwner);
            ApplyCharacterControllerOwnership();
            ResetPrediction();
        }

        public override void OnOwnershipServer(NetworkConnection prevOwner)
        {
            base.OnOwnershipServer(prevOwner);
            ApplyCharacterControllerOwnership();
            ResetPrediction();
        }

        /// <summary>
        /// Only the owning peer simulates CharacterController. Remotes (including on the server)
        /// must keep it disabled so the body's timeline can move the transform (BodyTimeline.Motion);
        /// an enabled CC ignores teleports and freezes server-side proximity (airlocks, etc.).
        /// </summary>
        private void ApplyCharacterControllerOwnership()
        {
            if (_characterController == null)
            {
                _characterController = GetComponent<CharacterController>();
            }

            if (_characterController == null)
            {
                return;
            }

            if (!IsOwner)
            {
                _characterController.enabled = false;
                return;
            }

            if (TryGetComponent(out Ragdoll ragdoll) && ragdoll.IsKnockedDown)
            {
                _characterController.enabled = false;
                return;
            }

            // A pure client instantiates the body at the origin and FishNet then writes the spawn
            // position to the transform. With auto sync transforms off, an already-enabled controller
            // keeps the origin, and its first Move puts the owner there (and, client-authoritative,
            // the server too). Re-enabling rebuilds it at the transform.
            _characterController.enabled = false;
            _characterController.enabled = true;
        }

        /// <summary>
        /// Server packs Floating SyncVar from full-map support so pure clients / remotes see deep space.
        /// </summary>
        protected override void ServerReconcileSpaceSupport()
        {
            if (BodyStateMachine == null)
            {
                return;
            }

            if (TryGetComponent(out Ragdoll ragdoll)
                && ragdoll.Presentation.IsRagdolled())
            {
                return;
            }

            HumanoidSupportState support = HumanoidSpaceSupport.GetSupportFor(this, ServerRoot);
            if (support == HumanoidSupportState.Unknown)
            {
                // Map/AOI not authoritative yet — never leave a stale Floating SyncVar packed.
                if (BodyStateMachine.Snapshot.IsFloating)
                {
                    BodyStateMachine.SetFloating(false);
                }

                return;
            }

            bool shouldFloat = support == HumanoidSupportState.Unsupported;
            if (BodyStateMachine.Snapshot.IsFloating != shouldFloat)
            {
                BodyStateMachine.SetFloating(shouldFloat);
            }
        }

        /// <summary>The owner each frame it can move: the combat aim, which the next step turns toward.</summary>
        protected override void ProcessCharacterMovement()
        {
            if (IsRagdolledForMovement())
            {
                ClearCombatAim();
                return;
            }

            SampleCombatAim();
        }

        /// <summary>The body lies ragdolled (or the server says it does), so it doesn't walk.</summary>
        private bool IsRagdolledForMovement()
        {
            TryGetComponent(out Ragdoll ragdoll);
            return (_healthController != null && BodyPresentationIntent.FromSnapshot(_healthController.Snapshot).IsRagdolled())
                || (ragdoll != null && ragdoll.Presentation.IsRagdolled());
        }

        /// <summary>
        /// When no plenum underfoot: Floating anim, no gravity/WASD, coast last planar velocity.
        /// Unknown (client AOI lag): never enter float. Skip gravity only while no physical floor
        /// exists yet (prevents fall-through); once colliders are underfoot, walk normally even if
        /// tile occupancy is still Incomplete. Keep coasting only if SyncVar already Floating.
        /// Returns true when the body floats this tick: the owner moves it here, and its step only eases the walk to rest
        /// and turns it (<see cref="BodyMoveFlags.HasRoot"/>, until P4.4). <paramref name="noGravity"/>: the AOI hold, a
        /// walk without gravity.
        /// </summary>
        private bool ServerSaysFloating => BodyStateMachine != null && BodyAnimationSnapshot.PackedIsFloating(BodyStateMachine.PackedState);

        private bool TryProcessSpaceFloat(HumanoidSupportState support, out bool noGravity)
        {
            noGravity = false;
            bool wasFloating = BodyStateMachine != null && BodyStateMachine.Snapshot.IsFloating;

            if (support == HumanoidSupportState.Supported)
            {
                // Remember the walk/run velocity in case the server flips Floating before this
                // peer can see the open tile (remote clients never return Unsupported).
                _lastGroundedVelocity = CaptureLivingCoastVelocity();

                // Always clear: a pure client adopts a coast only while this is zero, so a value
                // kept through landing would launch its next float in the old direction.
                _move.CoastVelocity = Vector3.zero;

                if (wasFloating)
                {
                    BodyStateMachine.SetFloating(false);
                }

                return false;
            }

            if (support == HumanoidSupportState.Unknown && !wasFloating && !ServerSaysFloating)
            {
                // Tile knowledge incomplete (AOI miss) and the server doesn't float it (its Floating can beat the body there).
                // Floor colliders already mirrored: walk on, as holding forever soft-locks spawn while occupancy is Unknown.
                if (BodyGround.HasFloorUnder(_characterController, transform.position))
                {
                    ApplyCharacterControllerOwnership();
                    return false;
                }

                // No colliders yet: no gravity (fall-through), but allow planar walk and
                // keep the owner CharacterController enabled.
                ApplyCharacterControllerOwnership();
                noGravity = true;
                return false;
            }

            if (!wasFloating)
            {
                // A walk off the edge carries its speed; a body getting up over open space keeps the drift its
                // ragdoll handed over through AddCoastImpulse.
                _move.CoastVelocity = ResolveCoastVelocity(CaptureLivingCoastVelocity(), _move.CoastVelocity);
                BodyStateMachine?.SetFloating(true);
            }
            else if (_move.CoastVelocity.sqrMagnitude <= 0.0001f)
            {
                // The server already flipped Floating while this peer still reads Unknown: the
                // local capture branch never ran. Coast with the last supported tick's velocity.
                _move.CoastVelocity = ResolveCoastVelocity(_move.CoastVelocity, _lastGroundedVelocity);
            }

            float deltaTime = StepDeltaTime;
            // Grab on (R4): within reach, held keys push with low traction and no keys brake.
            Vector3 push = Input.sqrMagnitude > 0.0001f ? InputToWorld(Input.normalized) : Vector3.zero;
            if (push != Vector3.zero || _move.CoastVelocity.sqrMagnitude > 0.0001f)
            {
                _move.CoastVelocity = ZeroGravityRules.TractionStep(_move.CoastVelocity, push, HasStructureInReach(), WalkSpeed,
                    WalkAcceleration, deltaTime);
            }

            if (_move.CoastVelocity.sqrMagnitude > 0.0001f)
            {
                _characterController.Move(_move.CoastVelocity * deltaTime);
            }

            // The step eases the walk to rest without moving the body, and turns it only to an aim.
            IntendedMovement = Vector3.zero;
            PublishLocomotionVelocity(Vector3.zero, 0f);
            return true;
        }

        private bool ShouldCoast(HumanoidSupportState support)
        {
            if (support == HumanoidSupportState.Unsupported)
            {
                return true;
            }

            return support == HumanoidSupportState.Unknown
                && BodyStateMachine != null
                && BodyStateMachine.Snapshot.IsFloating;
        }

        /// <summary>
        /// Coast velocity on entering space float: a locally captured velocity wins; otherwise the
        /// last supported-frame velocity is used (server Floating SyncVar outran local AOI).
        /// </summary>
        public static Vector3 ResolveCoastVelocity(Vector3 captured, Vector3 lastGrounded) =>
            captured.sqrMagnitude > 0.0001f ? captured : lastGrounded;

        private Vector3 CaptureLivingCoastVelocity()
        {
            if (TargetMovement.sqrMagnitude < 0.0001f)
            {
                return Vector3.zero;
            }

            float healthMultiplier = _healthController != null
                ? _healthController.Snapshot.MovementSpeedMultiplier
                : 1f;
            float exertionFactor = _staminaController != null
                ? SprintExertion.MovementSpeedFactor(_staminaController.ExertionPenalty)
                : 1f;
            float gait = FilterSpeed();
            float speed = _movementSpeed * healthMultiplier * GaitSpeedFactor() * exertionFactor * gait;
            return TargetMovement.normalized * speed;
        }

        protected override float FilterSpeed()
        {
            // Exhaustion no longer hard-blocks run (stamina.md §3); ExertionPenalty slows MovePlayer.
            return IsRunning ? RunAnimatorValue : WalkAnimatorValue;
        }

        /// <summary>A living body moves in <see cref="WalkStep"/>, once per tick.</summary>
        protected override void MovePlayer()
        {
        }

        /// <summary>World m/s per gait unit: the stance and gait, health, exertion and gear.</summary>
        private float WorldSpeedPerGaitFor(bool facesAim, bool running)
        {
            // Health rewrite: MovementSpeedMultiplier subsumes the legacy per-foot FeetHealthFactor
            // (it already derives from LeftLeg/RightLeg zone damage). Combat scaling is orthogonal.
            float healthMultiplier = _healthController != null
                ? _healthController.Snapshot.MovementSpeedMultiplier
                : 1f;
            float exertionFactor = _staminaController != null
                ? SprintExertion.MovementSpeedFactor(_staminaController.ExertionPenalty)
                : 1f;

            return _movementSpeed * healthMultiplier * GaitSpeedFactor(facesAim, running) * exertionFactor * GearSpeedFactor;
        }

        /// <summary>
        /// World speed scale for the current stance and gait, so each matches its clips' cadence.
        /// Combat walk/run clips share a cadence across melee and ranged; peaceful walk is unscaled. A body aiming a throw
        /// strafes, at the combat stance's speeds.
        /// </summary>
        private float GaitSpeedFactor() => GaitSpeedFactor(FacesAim, IsRunning);

        private float GaitSpeedFactor(bool facesAim, bool running)
        {
            if (facesAim)
            {
                return running ? _combatRunSpeedFactor : _combatWalkSpeedFactor;
            }

            return running ? _peacefulRunSpeedFactor : 1f;
        }
    }

}
