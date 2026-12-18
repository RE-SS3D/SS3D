using Cysharp.Threading.Tasks;
using FishNet.Connection;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Health;
using SS3D.Systems.Stamina;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Controls the movement for living biped characters that use the same armature as the human model uses.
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

        /// <summary>This body carries a machine in both hands (<see cref="CarryHands"/>): it walks.</summary>
        public bool IsCarryingMachine => CarryHands.IsCarrying(NetworkObject);

        /// <summary>Let go of whatever this body drags: Drop on the dragging hand, or a click on its badge (Decision 10).</summary>
        [FishNet.Object.ServerRpc]
        public void CmdReleaseDrag()
        {
            DragTarget?.ServerSetDrag(false, transform);
        }

        /// <summary>Exhausted and wading bodies move slower; feet slow by the same factor (synced state, so remotes match).</summary>
        public override float LocomotionPlaybackRate => GearSpeedFactor * WadeSpeedFactor * (_staminaController != null
            ? SprintExertion.MovementSpeedFactor(_staminaController.StepExertionPenalty)
            : 1f);

        /// <summary>The run toggle survives, so sprinting returns when the boots let go (armor.md §3) or the drag ends: a drag goes at walk speed (M15 Decision 11).</summary>
        public override bool IsRunning => RunsWith(base.IsRunning);

        /// <summary>Whether the body runs with the run toggle at <paramref name="toggle"/>: boots, health, a drag and a carried machine can stop it.</summary>
        private bool RunsWith(bool toggle) => toggle && (_evaGear == null || !_evaGear.MagbootsAnchored)
            && (_healthController == null || _healthController.Snapshot.CanSprint) && !IsDragging && !IsCarryingMachine && !SeatRegistry.TryGetSeatOf(gameObject, out _);

        /// <summary>World speed scale from worn gear. Reads synced state, because movement is owner-side.</summary>
        public float GearSpeedFactor => _evaGear != null ? _evaGear.MovementSpeedFactor : 1f;

        /// <summary>World speed scale from deep liquid the body wades through: the server's liquid there, a client's as drawn.</summary>
        public float WadeSpeedFactor => Liquids.FloorLiquidWading.SpeedFactor(transform.position, IsServerInitialized);

        /// <summary>
        /// What the movement step carries from tick to tick (<see cref="BodyMoveStep"/>), the coast while floating included.
        /// The root is the step's pose only during a tick: between ticks <see cref="_rootSmoother"/> draws it eased.
        /// </summary>
        private BodyMoveState _move = new() { MovedShare = 1f };
        private readonly BodyRootSmoother _rootSmoother = new();

        /// <summary>Planar coast velocity while floating, as this peer's last step left it (the server's is the real one).</summary>
        public Vector3 CoastVelocity => _move.CoastVelocity;

        /// <summary>The walk this peer's last step asked for, m/s: a body braced into the wind isn't floored (<see cref="SS3D.Systems.Atmospherics.AtmosWind.IsBraced"/>).</summary>
        public Vector3 WindBrace => _move.Brace;

        /// <summary>The owner steps once per tick (body network state Phase 4, P4.1).</summary>
        public override float StepDeltaTime => TimeManager != null ? (float)TimeManager.TickDelta : Time.deltaTime;

        /// <summary>Peaceful walk speed: the traction cap and the braking reference (Decision 4).</summary>
        public float WalkSpeed => _movementSpeed * WalkAnimatorValue;

        /// <summary>Peaceful run speed: no impulse pushes a coast past it (Decision 6).</summary>
        public float RunSpeed => _movementSpeed * RunAnimatorValue * _peacefulRunSpeedFactor;

        /// <summary>
        /// Walking acceleration, which traction is a share of (M15 Decision 34): run speed gained in <see cref="TractionRampTime"/>.
        /// Walking eases with <see cref="MovementInertia"/>; traction keeps the value it was tuned at.
        /// </summary>
        public float WalkAcceleration => _movementSpeed * RunAnimatorValue / TractionRampTime;

        /// <summary>
        /// Server: a push on the coast (a throw's recoil), taken by the body's next step (P4.4). Only lands while floating:
        /// on the deck there is no coast.
        /// </summary>
        public void ServerAddCoastImpulse(Vector3 impulse) => _serverPushes.CoastImpulse(impulse);

        /// <summary>Server: a rolling seat's push (a spray, a bump): adds to the shove, held to <paramref name="cap"/> m/s, and kicks the spin, °/s.</summary>
        public void ServerAddSeatPush(Vector3 velocity, float cap, float spin) => _serverPushes.AddSeatPush(velocity, cap, spin);

        /// <summary>Server: a blast's shove on the upright body, taken by its next step and dying away there (P4.4).</summary>
        public void ServerShove(Vector3 velocity) => _serverPushes.Shove(velocity);

        private bool HasStructureInReach() => ZeroGravityReach.IsStructureInReach(
            transform.position + Vector3.up * (_characterController != null ? _characterController.height * 0.5f : 0.9f));

        public override void OnStartClient()
        {
            base.OnStartClient();
            ApplyCharacterControllerOwnership();
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _healthController = GetComponent<HumanHealthController>(); // Not OnStartClient: a dedicated server steps too.
            _evaGear = GetComponent<EvaGearController>();
            PlayerLoopHelper.AddAction(PlayerLoopTiming.PreLateUpdate, new OwnerRootDraw(this));
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            BodyMoveStep.Stop(ref _move);
        }

        protected override void OnThrowFacingStarted() => _move.ThrowTurnRate = 0f;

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
        internal void ApplyCharacterControllerOwnership()
        {
            if (_characterController == null)
            {
                _characterController = GetComponent<CharacterController>();
            }

            if (_characterController == null)
            {
                return;
            }

            if (!IsOwner || StowRegistry.IsStowed(gameObject)) // a stowed body touches nothing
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
        /// Server packs Floating SyncVar from full-map support so pure clients / remotes see deep space. A body someone owns
        /// floats in its step instead (<see cref="BodyPushStep.SetFloating"/>).
        /// </summary>
        protected override void ServerReconcileSpaceSupport()
        {
            if (BodyStateMachine == null || StepsHere)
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

        /// <summary>The walk's velocity, gear included, as the body leaves the floor: the coast it floats off with.</summary>
        private Vector3 WalkVelocity(bool facesAim, bool running) => _move.Movement.sqrMagnitude < 0.0001f ? Vector3.zero
            : _move.Movement.normalized * (WorldSpeedPerGaitFor(facesAim, running) * (running ? RunAnimatorValue : WalkAnimatorValue));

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
                ? SprintExertion.MovementSpeedFactor(_staminaController.StepExertionPenalty)
                : 1f;

            return _movementSpeed * healthMultiplier * GaitSpeedFactor(facesAim, running) * exertionFactor * GearSpeedFactor
                   * WadeSpeedFactor * SeatedStep.SpeedFactor(gameObject);
        }

        /// <summary>
        /// World speed scale for the stance and gait, so each matches its clips' cadence.
        /// Combat walk/run clips share a cadence across melee and ranged; peaceful walk is unscaled. A body aiming a throw
        /// strafes, at the combat stance's speeds.
        /// </summary>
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
