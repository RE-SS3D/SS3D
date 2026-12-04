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
    public class HumanoidLivingController : HumanoidController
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

        /// <summary>
        /// Facing where it goes (Peaceful, not dragging), the body's movement turns with its heading, so it turns round in an
        /// arc; strafing (a combat stance, a throw's aim) or pulling a body, it does not (<see cref="MovementInertia"/>). A
        /// dragging body still turns to face its movement, at the same limited rate.
        /// </summary>
        private bool TurnsWithHeading => !FacesAim && !IsDragging;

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
        public override bool IsRunning => base.IsRunning && (_evaGear == null || !_evaGear.MagbootsAnchored)
            && (_healthController == null || _healthController.Snapshot.CanSprint) && !IsDragging;

        /// <summary>World speed scale from worn gear. Reads synced state, because movement is owner-side.</summary>
        public float GearSpeedFactor => _evaGear != null ? _evaGear.MovementSpeedFactor : 1f;

        /// <summary>
        /// What the movement step carries from tick to tick (<see cref="BodyMoveStep"/>), the coast while floating included.
        /// The root is the step's pose only during a tick: between ticks <see cref="_rootSmoother"/> draws it eased.
        /// </summary>
        private BodyMoveState _move = new() { MovedShare = 1f };
        private readonly BodyRootSmoother _rootSmoother = new();
        private bool _tickSubscribed;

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
            if (!_tickSubscribed && TimeManager != null)
            {
                TimeManager.OnTick += HandleTick;
                _tickSubscribed = true;
            }
        }

        public override void OnStopClient()
        {
            if (_tickSubscribed && TimeManager != null)
            {
                TimeManager.OnTick -= HandleTick;
            }

            _tickSubscribed = false;
            _rootSmoother.Stop(transform);
            base.OnStopClient();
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

        /// <summary>The owner, once per tick: the movement step, from the pose the last one left the root in.</summary>
        private void HandleTick()
        {
            if (!enabled || !IsOwner || !PrepareOwnerMovement())
            {
                _rootSmoother.Stop(transform);
                return;
            }

            _rootSmoother.BeginStep(transform);
            if (StepMovement())
            {
                _rootSmoother.EndStep(transform);
            }
            else
            {
                _rootSmoother.Stop(transform);
            }
        }

        /// <summary>Each frame, after the tick: the owner's root drawn between its last two steps.</summary>
        private void HandleDraw(ref EventContext context, in PreLateUpdateEvent e)
        {
            if (IsOwner && TimeManager != null)
            {
                _rootSmoother.Draw(transform, (float)TimeManager.GetTickPercentAsDouble());
            }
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
        }

        public override void OnOwnershipServer(NetworkConnection prevOwner)
        {
            base.OnOwnershipServer(prevOwner);
            ApplyCharacterControllerOwnership();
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

            HumanoidSupportState support = HumanoidSpaceSupport.GetSupportFor(this, transform.position);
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
        /// One movement step on the tick's delta: gravity, the walk or the float. False when the body didn't step (it lies
        /// ragdolled).
        /// </summary>
        private bool StepMovement()
        {
            if (_healthController != null
                && BodyPresentationIntent.FromSnapshot(_healthController.Snapshot).IsRagdolled())
            {
                Input = Vector2.zero;
                TargetMovement = Vector3.zero;
                IntendedMovement = Vector3.zero;
                ResetMove();
                return false;
            }

            if (TryGetComponent(out Ragdoll ragdoll)
                && ragdoll.Presentation.IsRagdolled())
            {
                // Collapse disables this controller; do not Move gravity/CC while down (fights ragdoll).
                return false;
            }

            HumanoidSupportState support = HumanoidSpaceSupport.GetSupportFor(this, transform.position);
            bool coasting = ShouldCoast(support);
            // Avoid publishing walk Speed the same tick we enter space float (clears Floating via gait).
            ProcessPlayerInput(publishSpeed: !coasting);
            if (BodyStateMachine != null && BodyStateMachine.Snapshot.IsBeingDragged)
            {
                if (ragdoll != null && ragdoll.IsDowned)
                {
                    // A dragged Downed body holds still: the rope moves it (M15 Decision 14).
                    Input = Vector2.zero;
                }
                else if (Input.sqrMagnitude > 0.0001f && TryGetComponent(out BodyDraggable draggable))
                {
                    // A standing player walks out of a drag (M15 Decision 86); the server ends it.
                    draggable.RequestBreakFree();
                }
            }

            if (TryProcessSpaceFloat(support))
            {
                return true;
            }

            // Gravity only snaps onto a floor collider. Tile support ignores height, so a body that
            // fell below the deck (plenum known, floor collider not mirrored yet) would otherwise
            // read as Supported and fall forever. Invincible walkers also cross open space this way.
            if (HasPhysicalFloorUnderfoot())
            {
                // A snap, not a fall: the controller stops on the floor, so the distance needs no scaling by the tick.
                _characterController.Move(Physics.gravity);
            }
            else
            {
                // Stranded above the deck (e.g. recovered from a ragdoll over the station): fall back down.
                float drop = HumanoidSpaceSupport.GetDropToDeck(transform.position, -Physics.gravity.y * StepDeltaTime);
                if (drop > 0f)
                {
                    _characterController.Move(Vector3.down * drop);
                }
            }

            WalkStep();
            return true;
        }

        /// <summary>
        /// The walk: <see cref="BodyMoveStep"/> eases the movement toward the input and turns the body, then the controller
        /// moves it. The rope trails whatever way the body faces (M15 Decision 12), so a drag no longer locks facing.
        /// </summary>
        private void WalkStep()
        {
            float deltaTime = StepDeltaTime;
            bool hasInput = Input.magnitude != 0;
            Vector3 intent = InputToWorld(Input);
            BodyMoveInput input = new()
            {
                Intent = intent,
                TurnsWithHeading = TurnsWithHeading,
                Facing = ResolveFacing(hasInput, out float facingYaw),
                FacingYaw = facingYaw,
            };

            IntendedMovement = intent;
            WorldSpeedPerGait = WorldSpeedPerGaitNow();
            _move.Position = transform.position;
            _move.Rotation = transform.rotation;
            Vector3 step = BodyMoveStep.Plan(ref _move, input, _movementFeel, _combatRotationLerpMultiplier, WorldSpeedPerGait, deltaTime);
            transform.rotation = _move.Rotation;
            Vector3 before = transform.position;
            _characterController.Move(step);
            BodyMoveStep.Settle(ref _move, step, transform.position - before, deltaTime);
            _move.Position = transform.position;
            TargetMovement = _move.Movement;
            MovedShare = _move.MovedShare;
            PlaceMovementTarget();
            // Eased magnitude, not the gait target: animation and world speed ramp together (scaled to the share actually
            // moved, see MovedShare).
            PublishLocomotionVelocity(TargetMovement, TargetMovement.magnitude);
        }

        /// <summary>
        /// When no plenum underfoot: Floating anim, no gravity/WASD, coast last planar velocity.
        /// Unknown (client AOI lag): never enter float. Skip gravity only while no physical floor
        /// exists yet (prevents fall-through); once colliders are underfoot, walk normally even if
        /// tile occupancy is still Incomplete. Keep coasting only if SyncVar already Floating.
        /// Returns true when space float / AOI hold consumed this frame.
        /// </summary>
        private bool TryProcessSpaceFloat(HumanoidSupportState support)
        {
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

            if (support == HumanoidSupportState.Unknown && !wasFloating)
            {
                // Tile knowledge incomplete (!HasPlenum / AOI miss). Do not float.
                // If floor colliders already mirrored, resume normal loco — holding forever
                // soft-locks spawn after the map is visible but occupancy still Unknown.
                if (HasPhysicalFloorUnderfoot())
                {
                    ApplyCharacterControllerOwnership();
                    return false;
                }

                // No colliders yet: no gravity (fall-through), but allow planar walk and
                // keep the owner CharacterController enabled.
                ApplyCharacterControllerOwnership();
                ProcessUnknownAoiHold();
                return true;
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

            // The walk eases to rest without moving the body, and it turns only to an aim.
            IntendedMovement = Vector3.zero;
            BodyMoveInput input = new() { Facing = ResolveFacing(false, out float facingYaw), FacingYaw = facingYaw };
            _move.Rotation = transform.rotation;
            BodyMoveStep.Plan(ref _move, input, _movementFeel, _combatRotationLerpMultiplier, WorldSpeedPerGait, deltaTime);
            transform.rotation = _move.Rotation;
            _move.Position = transform.position;
            TargetMovement = _move.Movement;
            PlaceMovementTarget();
            PublishLocomotionVelocity(Vector3.zero, 0f);
            return true;
        }

        /// <summary>
        /// AOI gap with no floor colliders: skip gravity, still accept WASD so spawn is not frozen.
        /// </summary>
        private void ProcessUnknownAoiHold() => WalkStep();

        /// <summary>
        /// True when a non-trigger collider sits under the capsule (tile meshes mirrored even if
        /// <see cref="HumanoidSpaceSupport"/> is still Unknown).
        /// </summary>
        private bool HasPhysicalFloorUnderfoot()
        {
            if (_characterController == null)
            {
                return false;
            }

            float probe = (_characterController.height * 0.5f) + _characterController.skinWidth + 0.2f;
            Vector3 origin = transform.position + Vector3.up * 0.05f;
            return Physics.Raycast(origin, Vector3.down, probe, StationBounds.WithoutCeiling(Physics.DefaultRaycastLayers),
                QueryTriggerInteraction.Ignore);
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

        /// <summary>World m/s per gait unit now: the stance and gait, health, exertion and gear.</summary>
        private float WorldSpeedPerGaitNow()
        {
            // Health rewrite: MovementSpeedMultiplier subsumes the legacy per-foot FeetHealthFactor
            // (it already derives from LeftLeg/RightLeg zone damage). Combat scaling is orthogonal.
            float healthMultiplier = _healthController != null
                ? _healthController.Snapshot.MovementSpeedMultiplier
                : 1f;
            float exertionFactor = _staminaController != null
                ? SprintExertion.MovementSpeedFactor(_staminaController.ExertionPenalty)
                : 1f;

            return _movementSpeed * healthMultiplier * GaitSpeedFactor() * exertionFactor * GearSpeedFactor;
        }

        /// <summary>
        /// World speed scale for the current stance and gait, so each matches its clips' cadence.
        /// Combat walk/run clips share a cadence across melee and ranged; peaceful walk is unscaled. A body aiming a throw
        /// strafes, at the combat stance's speeds.
        /// </summary>
        private float GaitSpeedFactor()
        {
            if (FacesAim)
            {
                return IsRunning ? _combatRunSpeedFactor : _combatWalkSpeedFactor;
            }

            return IsRunning ? _peacefulRunSpeedFactor : 1f;
        }
    }

}
