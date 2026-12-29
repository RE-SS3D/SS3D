using Coimbra.Services.Events;
using Coimbra.Services.PlayerLoopEvents;
using FishNet.Connection;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inputs;
using SS3D.Systems.Screens;
using SS3D.Systems.Selection;
using System;
using UnityEngine;
using UnityEngine.InputSystem;
using Actor = SS3D.Core.Behaviours.Actor;
using InputSubSystem = SS3D.Systems.Inputs.InputSubSystem;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Controls the movement for biped characters that use the same armature
    /// as the human model uses.
    /// </summary>
    [RequireComponent(typeof(Entity))]
    [RequireComponent(typeof(AnimationOrchestrator))]
    [RequireComponent(typeof(HumanoidBodyStateMachine))]
    [RequireComponent(typeof(Animator))]
    public abstract class HumanoidController : NetworkActor
    {
        #region Fields
        public event Action<float> OnSpeedChangeEvent;
        /// <summary>Local-space planar locomotion (VelX, VelZ) and Turn (-1..1) for the 2D blend tree.</summary>
        public event Action<float, float, float> OnLocomotionVelocityChanged;

        [Header("Components")] 
        [SerializeField] protected Entity _entity;

        [Header("Movement Settings")]
        [SerializeField] protected float _movementSpeed;
        /// <summary>How movement follows the input: its inertia and how fast it turns (<see cref="MovementInertia"/>).</summary>
        [SerializeField] protected MovementFeel _movementFeel = new();
        /// <summary>What the movement's inertia carries between frames: reset it with <see cref="TargetMovement"/> to stop dead.</summary>
        protected MovementInertia.State _movementState;
        /// <summary>A ghost's yaw slerp rate toward its move direction (a living body faces its heading, <see cref="MovementFeel"/>).</summary>
        [SerializeField] protected float _facingTurnRate = 15f;
        /// <summary>Yaw turn rate while aiming in combat (lower than peaceful for less twitchy facing).</summary>
        [SerializeField] protected float _combatRotationLerpMultiplier = 3.5f;
        [SerializeField] protected float _turnVelocityScale = 4f;
        /// <summary>Combat gaits are slower than peaceful — scale world speed to match Mixamo cadence.</summary>
        [SerializeField] protected float _combatWalkSpeedFactor = 0.7f;
        /// <summary>Combat run world speed factor (0.5 → 2.5 m/s). Melee/Ranged clip timeScales are calibrated from it: rerun SS3D → Animation → Rebuild Combat Stance Blend Trees after changing.</summary>
        [SerializeField] protected float _combatRunSpeedFactor = 0.5f;
        /// <summary>
        /// Peaceful run (sprint) world speed factor (0.8 → 4 m/s). Mix_Running is authored at ~3.9 m/s,
        /// so this also keeps the feet planted; peaceful walk is unscaled (1.5 m/s vs the clip's 1.57).
        /// </summary>
        [SerializeField] protected float _peacefulRunSpeedFactor = 0.8f;

        [Header("Movement IK Targets")]
        [SerializeField] private Transform _movementTarget;

        /// <summary>
        /// The highest the body aims, metres above its feet (the owner, 2026-12-08: "make the general aimed point max height at
        /// 1.32 so the character isnt looking upwards all the time"). A cursor over a wall top or a tall object is aimed at
        /// level with this instead. Only the pose and the pitch sent to others: a shot still goes where the cursor is.
        /// </summary>
        [Header("Combat Aim")]
        [SerializeField] private float _maxAimHeightAboveFeet = 1.32f;

        [Header("Run/Walk")]
        private bool _isRunning;

        [Header("Debug Info")]
        protected Vector3 AbsoluteMovement;
        protected Vector2 Input;
        public Vector3 TargetMovement;

        /// <summary>Where the input means the body to go this frame, gait units (walk 0.3, run 1.0): what <see cref="TargetMovement"/> eases toward.</summary>
        public Vector3 IntendedMovement { get; protected set; }

        /// <summary>World metres per second per gait unit of the last move (stance, gait, health, exertion and gear).</summary>
        public float WorldSpeedPerGait { get; protected set; }

        /// <summary>
        /// Where the input means the body to go, planar world m/s, cut by how much of its movement the floor let through
        /// (<see cref="MovedShare"/>), so a body walking into a wall means to stand. Only the owner's is meaningful.
        /// </summary>
        public Vector3 IntendedVelocity => IntendedMovement * (WorldSpeedPerGait * MovedShare);

        private Actor _camera;
        protected Controls.MovementActions MovementControls;
        protected Controls.HotkeysActions HotkeysControls;
        private InputSubSystem _inputSystem;
        private IInputHandle _gameplayHandle;
        private HumanoidBodyStateMachine _bodyStateMachine;
        private bool _inputSubscribed;

        /// <summary>
        /// The run toggle (Caps Lock) is bound while the local player owns the body, switched on or not: the ragdoll switches the
        /// controller off while the body is down, and a press then was lost until it got up (the owner, 2026-12-14).
        /// </summary>
        private bool _runToggleBound;
        private float _previousYaw;
        private float _heldFacingYaw;

        /// <summary>The first tick (<c>TimeManager.LocalTick</c>) the held facing no longer holds; 0 for none.</summary>
        private uint _heldFacingUntilTick;
        private float _throwFacingYaw;
        private uint _throwFacingUntilTick;

        /// <summary>The combat aim's yaw the owner last sampled (<see cref="SampleCombatAim"/>), and whether it has one.</summary>
        private float _combatAimYaw;
        private bool _hasCombatAim;
        private float _swingFacingYaw;
        private uint _swingFacingUntilTick;
        private float _lookFacingYaw;
        private uint _lookFacingUntilTick;
        private const float DefaultWalkAnimatorValue = .3f;
        private const float DefaultRunAnimatorValue = 1f;
        #endregion

        #region Properties
        /// <summary>What this body moves and turns with (the animation viewer drives its bodies by the Human prefab's).</summary>
        public LocomotionTuning Tuning => new(_movementSpeed, _peacefulRunSpeedFactor, _combatWalkSpeedFactor, _combatRunSpeedFactor, _facingTurnRate,
            _combatRotationLerpMultiplier, _turnVelocityScale, _movementFeel);

        public virtual float WalkAnimatorValue => DefaultWalkAnimatorValue;
        public virtual float RunAnimatorValue => DefaultRunAnimatorValue;
        public virtual bool IsRunning => _isRunning || RunKeyHeld;

        /// <summary>
        /// The Run key (Space) is down, on the body the local player controls. Polled, so it follows the input
        /// context: it reads false while typing, in a menu or in the Map Editor. Other players' bodies never read it.
        /// </summary>
        protected bool RunKeyHeld => _inputSubscribed && _inputSystem != null && _inputSystem.Run.IsPressed();

        /// <summary>
        /// Locomotion clip playback multiplier for slowdowns the blend tree's calibrated speeds do
        /// not know about (exhaustion). Read on every peer, so it must come from synced state.
        /// </summary>
        public virtual float LocomotionPlaybackRate => 1f;
        protected HumanoidBodyStateMachine BodyStateMachine => _bodyStateMachine;
        #endregion

        public override void OnStartClient()
        {
            base.OnStartClient();

            if (IsOwner)
            {
                SubscribeToInput();
            }
        }

        public override void OnOwnershipClient(NetworkConnection prevOwner)
        {
            base.OnOwnershipClient(prevOwner);

            // Destroyed by a death (Human.RpcDestroyComponents runs at once on a host) before this client heard of the owner
            // it was given a tick earlier: FishNet still calls it, and binding input here would outlive it.
            if (this == null)
            {
                return;
            }

            if (IsOwner)
            {
                SubscribeToInput();
            }
            else
            {
                // Whoever had it: on a host prevOwner is already the new owner, and both do nothing on a body that has no input.
                UnsubscribeFromInput();
                BindRunToggle(false);
            }

            OnOwnershipClientAlive();
        }

        /// <summary>Client: the owner changed and this controller is still there (a death hasn't destroyed it first).</summary>
        protected virtual void OnOwnershipClientAlive()
        {
        }
        protected override void OnAwake()
        {
            base.OnAwake();
            
            Setup();
        }

        protected override void OnEnabled()
        {
            base.OnEnabled();

            if (IsOwner)
            {
                SubscribeToInput();
            }
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();

            // Not gated on IsOwner: ownership is already gone when a session ends and the body is torn down,
            // which leaked the Gameplay input context into the main menu. The run toggle stays bound while it is still owned.
            UnsubscribeFromInput();
            if (!IsOwner)
            {
                BindRunToggle(false);
            }

            TargetMovement = Vector3.zero;
            IntendedMovement = Vector3.zero;
            _movementState = default;
        }

        private void Setup()
        {
            _camera = SubSystems.Get<CameraSubSystem>().PlayerCamera;
            _entity.OnMindChanged += HandleControllingPlayerChanged;
            _bodyStateMachine = GetComponent<HumanoidBodyStateMachine>();
            _previousYaw = transform.eulerAngles.y;
            EnsureInputReady();
            AddHandle(UpdateEvent.AddListener(HandleUpdate));
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            BindRunToggle(false);
        }

        protected override void OnDestroyed()
        {
            base.OnDestroyed();
            BindRunToggle(false);
        }

        private void SubscribeToInput()
        {
            EnsureInputReady();
            BindRunToggle(true);

            // A body that gets its owner while it is switched off would never unbind; OnEnabled binds it if it comes on.
            if (_inputSystem == null || _inputSubscribed || !isActiveAndEnabled)
            {
                return;
            }

            // Gameplay context enables Movement, Camera, Interactions and Hotkeys; it is released
            // deterministically on unsubscribe, so no per-frame re-enabling is needed.
            _gameplayHandle = _inputSystem.PushContext(InputContext.Gameplay);
            _inputSubscribed = true;
        }

        private void BindRunToggle(bool bind)
        {
            if (_inputSystem == null || bind == _runToggleBound)
            {
                return;
            }

            if (bind)
            {
                MovementControls.ToggleRun.performed += HandleToggleRun;
            }
            else
            {
                MovementControls.ToggleRun.performed -= HandleToggleRun;
            }

            _runToggleBound = bind;
        }

        private void EnsureInputReady()
        {
            if (_inputSystem != null)
            {
                return;
            }

            _inputSystem = SubSystems.Get<InputSubSystem>();
            if (_inputSystem == null)
            {
                return;
            }

            Controls controls = _inputSystem.Inputs;
            MovementControls = controls.Movement;
            HotkeysControls = controls.Hotkeys;
        }

        private void UnsubscribeFromInput()
        {
            if (_inputSystem == null || !_inputSubscribed)
            {
                return;
            }

            _gameplayHandle?.Dispose();
            _gameplayHandle = null;
            _inputSubscribed = false;
        }

        private void HandleControllingPlayerChanged(Mind mind)
        {
            OnSpeedChanged(0);
        }

        private void HandleUpdate(ref EventContext context, in UpdateEvent updateEvent)
        {
            // Active too: a host keeps a despawned body switched off for a moment, and it would bind its input again.
	        if (!isActiveAndEnabled)
	        {
		        return;
	        }

            // Dedicated server never owns the body — still pack Floating from full-map support.
            if (IsServerInitialized)
            {
                ServerReconcileSpaceSupport();
            }

            if (!IsOwner || !PrepareOwnerMovement())
            {
                return;
            }

            ProcessCharacterMovement();
        }

        /// <summary>The owner: makes sure its input is live, and false (with the gait at rest) while the body can't move.</summary>
        protected bool PrepareOwnerMovement()
        {
            EnsureInputReady();
            SubscribeToInput();
            if (StowRegistry.TryGet(gameObject, out IBodyStow stow))
            {
                // Inside a disposal unit or its pipes: no walking, but trying to is how the body gets out, or is heard.
                stow.OwnerInput(MovementControls.Movement.ReadValue<Vector2>().sqrMagnitude > 0.01f, RunKeyHeld, Time.deltaTime);
                OnSpeedChanged(0);
                return false;
            }

            if (_bodyStateMachine != null && _bodyStateMachine.Snapshot.State == BodyState.Seated)
            {
                // Seated, holding the run key stands up; the move keys spin a fixed seat or roll a rolling one, in the step
                // (owner, 2026-12-15).
                _bodyStateMachine.OwnerSeatedInput(InputToWorld(MovementControls.Movement.ReadValue<Vector2>()), RunKeyHeld, Time.deltaTime);
            }

            if (_bodyStateMachine != null && !_bodyStateMachine.Capabilities.CanMove && !_bodyStateMachine.Capabilities.CanRotate)
            {
                OnSpeedChanged(0);
                return false;
            }

            return true;
        }

        /// <summary>
        /// The seconds the owner's movement step covers: a frame here, a tick for a living body
        /// (<see cref="HumanoidLivingController"/>). What reads the gait the step publishes integrates over this.
        /// </summary>
        public virtual float StepDeltaTime => Time.deltaTime;

        /// <summary>
        /// Server-only: reconcile Floating SyncVar from tile support. Living overrides; ghosts no-op.
        /// </summary>
        protected virtual void ServerReconcileSpaceSupport()
        {
        }

        /// <summary>
        /// The owner's movement each frame it can move: a ghost's whole step; a living body samples its aim here and steps
        /// once per tick.
        /// </summary>
        protected abstract void ProcessCharacterMovement();
    
        /// <summary>
        /// Gets the mouse position and updates the mouse IK targets while maintaining the player height
        /// </summary>
        private void UpdateMousePositionTransforms()
        {
            // Ray ray = _camera.ScreenPointToRay(Mouse.current.position.ReadValue());
            // Vector3 mousePos = ray.origin - ray.direction * (ray.origin.y / ray.direction.y);
            // mousePos = new Vector3(mousePos.x, transform.position.y, mousePos.z);
            
            // _mouseDirectionTransform.LookAt(mousePos);
            // _mousePositionTransform.position = mousePos;
        }

        /// <summary>
        /// Moves the movement target toward the camera-relative input with inertia (<see cref="MovementInertia"/>): the
        /// body gathers speed and carries it into a stop. With <paramref name="turnWithHeading"/> (a body facing where it
        /// goes) the way it moves turns at a limited rate and slows through a sharp turn, so it turns round in an arc;
        /// without (strafing, dragging, a ghost) a reversal slows through zero. <see cref="TargetMovement"/> magnitude is in
        /// gait units (walk 0.3, run 1.0) and drives both world speed and the blend.
        /// </summary>
        protected void MoveMovementTarget(Vector2 movementInput, bool turnWithHeading = false)
        {
            if (_camera == null)
            {
                _camera = SubSystems.Get<CameraSubSystem>().PlayerCamera;
            }

            Vector3 newTargetMovement = InputToWorld(movementInput);

            IntendedMovement = newTargetMovement;
            TargetMovement = turnWithHeading
                ? MovementInertia.StepTurning(TargetMovement, newTargetMovement, transform.forward, ref _movementState, Time.deltaTime, _movementFeel)
                : MovementInertia.Step(TargetMovement, newTargetMovement, ref _movementState, Time.deltaTime, _movementFeel);

            PlaceMovementTarget();
        }

        /// <summary>Moves the movement IK target to where <see cref="TargetMovement"/> points from the body.</summary>
        protected void PlaceMovementTarget()
        {
            AbsoluteMovement = TargetMovement + Position;
            _movementTarget.position = AbsoluteMovement;
        }

        /// <summary>Camera-relative movement input as a planar world vector (same length as the input).</summary>
        protected Vector3 InputToWorld(Vector2 movementInput)
        {
            if (_camera == null)
            {
                _camera = SubSystems.Get<CameraSubSystem>().PlayerCamera;
            }

            return InputToWorld(_camera, movementInput);
        }

        /// <summary>Movement input relative to <paramref name="camera"/> (null: the world's axes) as a planar world vector.</summary>
        public static Vector3 InputToWorld(Actor camera, Vector2 movementInput)
        {
            Vector3 forwardBasis = camera != null
                ? Vector3.Cross(camera.Right, Vector3.up).normalized
                : Vector3.forward;
            Vector3 rightBasis = camera != null
                ? Vector3.Cross(Vector3.up, camera.Forward).normalized
                : Vector3.right;
            return movementInput.y * forwardBasis + movementInput.x * rightBasis;
        }

        /// <summary>True while the owner is pressing a movement direction.</summary>
        public bool HasMovementInput => Input.sqrMagnitude > 0.0001f;

        /// <summary>
        /// Turns the body to <paramref name="yaw"/>, quickly but eased (<see cref="BodyMoveStep.HeldTurnSeconds"/>; it snapped
        /// until 2026-12-08), and keeps it there for <paramref name="seconds"/>, overriding combat facing and a standing body (an
        /// interaction faces what it acts on). Walking in Peaceful ends the hold: its legs only have forward clips, so a held
        /// sideways facing would play idle under a moving body. Owner only.
        /// </summary>
        public void HoldFacing(float yaw, float seconds)
        {
            // A held facing turns at the throw's turn rate: one that starts afresh (not out of a throw's turn, which it carries
            // on) starts from rest.
            if (!IsFacingHeld && !IsFacingThrow)
            {
                OnThrowFacingStarted();
            }

            _heldFacingYaw = yaw;
            _heldFacingUntilTick = TickAfter(seconds);
            _swingFacingUntilTick = 0;
            _lookFacingUntilTick = 0;
        }

        public bool IsFacingHeld => NowTick < _heldFacingUntilTick;

        /// <summary>
        /// Turns the body toward <paramref name="yaw"/> for <paramref name="seconds"/> (a throw readying or being thrown),
        /// easing round, moving or standing; meanwhile it strafes, as in a combat stance. Owner only.
        /// </summary>
        public void FaceThrow(float yaw, float seconds)
        {
            if (!IsFacingThrow)
            {
                OnThrowFacingStarted();
            }

            _throwFacingYaw = yaw;
            _throwFacingUntilTick = TickAfter(seconds);
        }

        public bool IsFacingThrow => NowTick < _throwFacingUntilTick;

        /// <summary>
        /// Turns the body toward <paramref name="yaw"/> for <paramref name="seconds"/>, as quickly as a held facing: a swing faces
        /// what was clicked, as in SS13 (<c>face_atom</c>), walking or standing. It strafes meanwhile, at full speed. Owner only.
        /// </summary>
        public void FaceSwing(float yaw, float seconds)
        {
            HoldFacing(yaw, 0f);
            _swingFacingYaw = yaw;
            _swingFacingUntilTick = TickAfter(seconds);
        }

        public bool IsFacingSwing => NowTick < _swingFacingUntilTick;

        /// <summary>A throw facing, or a held one, starts afresh: its turn starts from rest.</summary>
        protected virtual void OnThrowFacingStarted()
        {
        }

        /// <summary>
        /// Turns the standing body toward <paramref name="yaw"/> for <paramref name="seconds"/>, easing round (the head and
        /// torso looking at the cursor, <c>HeadLookAim</c>: past what they do, the body follows; <see cref="BodyFacing.Look"/>).
        /// Unlike <see cref="FaceThrow"/> it does not make the body a strafing one, and walking ends it (the walk faces where
        /// it goes), as a held facing does (<see cref="HoldFacing"/>). Owner only.
        /// </summary>
        public void FaceLook(float yaw, float seconds)
        {
            _lookFacingYaw = yaw;
            _lookFacingUntilTick = TickAfter(seconds);
        }

        public bool IsFacingLook => NowTick < _lookFacingUntilTick;

        /// <summary>Stops a look's turn where it is, instead of letting it settle: something else has the body now. Owner only.</summary>
        public void EndLookFacing() => _lookFacingUntilTick = 0;

        /// <summary>
        /// The body faces where it aims (an aimed gun or tool, or a throw), not where it moves, and strafes slower. Harm alone
        /// does neither, as in SS13 (the owner, 2026-12-25).
        /// </summary>
        protected bool FacesAim => AimsStance || IsFacingThrow;

        /// <summary>It moves another way than it faces: <see cref="FacesAim"/>, or a swing's facing, which doesn't slow it.</summary>
        protected bool Strafes => FacesAim || IsFacingSwing;

        /// <summary><see cref="Strafes"/>, for the owner's look to ask: a body facing its aim is not turned for the cursor too.</summary>
        public bool IsFacingAim => Strafes;

        /// <summary>The ranged stance, which a body takes only while it aims.</summary>
        public bool AimsStance => _bodyStateMachine != null && _bodyStateMachine.CombatMode == HumanoidCombatMode.Ranged;

        /// <summary>This peer's tick: facing windows count ticks, so a replayed step sees the same window.</summary>
        private uint NowTick => TimeManager != null ? TimeManager.LocalTick : 0;

        /// <summary>The first tick after <paramref name="seconds"/> from now.</summary>
        private uint TickAfter(float seconds)
        {
            if (TimeManager == null)
            {
                return 0;
            }

            uint ticks = (uint)Mathf.CeilToInt(Mathf.Max(0f, seconds) / (float)TimeManager.TickDelta);
            return TimeManager.LocalTick + ticks;
        }

        /// <summary>
        /// How the step turns the body (<see cref="BodyMoveStep"/>): a throw's facing, then an aimed stance's aim (a hold
        /// overrides it), then a swing's, else where it moves while there is input, else round toward the cursor it looks at, if
        /// it does. Walking without an aim ends a held facing and a look.
        /// </summary>
        protected BodyFacing ResolveFacing(bool hasInput, out float yaw)
        {
            yaw = 0f;
            if (!FacesAim)
            {
                if (IsFacingSwing)
                {
                    yaw = _swingFacingYaw;
                    return BodyFacing.Held;
                }

                if (!hasInput)
                {
                    if (IsFacingHeld)
                    {
                        yaw = _heldFacingYaw;
                        return BodyFacing.Held;
                    }

                    if (IsFacingLook)
                    {
                        yaw = _lookFacingYaw;
                        return BodyFacing.Look;
                    }

                    return BodyFacing.Keep;
                }

                _heldFacingUntilTick = 0;
                _lookFacingUntilTick = 0;
                return BodyFacing.Movement;
            }

            if (AimsStance && !_hasCombatAim)
            {
                return BodyFacing.Keep;
            }

            if (IsFacingThrow)
            {
                yaw = _throwFacingYaw;
                return BodyFacing.Throw;
            }

            if (IsFacingHeld)
            {
                yaw = _heldFacingYaw;
                return BodyFacing.Held;
            }

            yaw = _combatAimYaw;
            return BodyFacing.Aim;
        }

        /// <summary>
        /// Turns the body to where it moves. A body that turns with its heading (<see cref="MoveMovementTarget"/>) faces it,
        /// turning no faster than <see cref="MovementFeel.FacingTurnRate"/>: the heading already turns smoothly, and
        /// easing behind it would leave the legs walking sideways through a turn. Otherwise (a ghost) the facing eases toward
        /// the movement at <see cref="_facingTurnRate"/>.
        /// </summary>
        protected void RotatePlayerToMovement(bool facesHeading = false)
        {
            _heldFacingUntilTick = 0;
            _lookFacingUntilTick = 0;
            Vector3 flat = new(TargetMovement.x, 0f, TargetMovement.z);
            if (flat.sqrMagnitude < 1e-8f)
            {
                return;
            }

            Quaternion lookRotation = Quaternion.LookRotation(flat);
            transform.rotation = facesHeading
                ? Quaternion.RotateTowards(Rotation, lookRotation, _movementFeel.FacingTurnRate * Time.deltaTime)
                : Quaternion.Slerp(Rotation, lookRotation, Time.deltaTime * _facingTurnRate);
        }

        /// <summary>
        /// Moves the player to the target movement
        /// </summary>
        protected abstract void MovePlayer();
        
        /// <summary>
        /// Process the player movement input, smoothing it.
        /// </summary>
        /// <param name="publishSpeed">
        /// When false, skip OnSpeedChanged — used when predicted movement owns gait/speed publish
        /// so Update does not snap Speed/Vel ahead of the smoothed tick.
        /// </param>
        protected void ProcessPlayerInput(bool publishSpeed = true)
        {
            EnsureInputReady();

            if (_camera == null)
            {
                _camera = SubSystems.Get<CameraSubSystem>().PlayerCamera;
            }

            float x = MovementControls.Movement.ReadValue<Vector2>().x;
            float y = MovementControls.Movement.ReadValue<Vector2>().y;

            float inputFilteredSpeed = FilterSpeed();

            Input = Vector2.ClampMagnitude(new Vector2(x, y), inputFilteredSpeed);

            if (publishSpeed)
            {
                OnSpeedChanged(Input.magnitude != 0 ? inputFilteredSpeed * MovedShare : 0);
            }
        }

        /// <summary>
        /// Share (0–1) of the commanded ground move the body actually made, smoothed. Space Station 3D Deluxe's
        /// motion rule: the gait the animator, footsteps, stamina and body state see follows real movement, so
        /// pushing into a wall stands still rather than running on the spot, and sliding along one slows the gait.
        /// </summary>
        protected float MovedShare { get; set; } = 1f;

        /// <summary>
        /// Publishes local-space VelX/VelZ for the FreeformCartesian2D locomotion blend.
        /// Peaceful mode faces the move direction, so only forward gait is used.
        /// A body that faces its aim (an aimed gun, a throw) or its swing uses true strafe axes.
        /// </summary>
        protected void PublishLocomotionVelocity(Vector3 worldMoveDirection, float gaitSpeed)
        {
            gaitSpeed *= MovedShare;
            float velX = 0f;
            float velZ = 0f;

            if (gaitSpeed > 0.01f)
            {
                if (Strafes)
                {
                    Vector3 planar = worldMoveDirection;
                    planar.y = 0f;
                    if (planar.sqrMagnitude > 0.0001f)
                    {
                        Vector3 local = transform.InverseTransformDirection(planar.normalized);
                        velX = local.x * gaitSpeed;
                        velZ = local.z * gaitSpeed;
                    }
                }
                else
                {
                    // Body rotates to face movement — keep blend on the forward axis only so
                    // turn/strafe clips do not pop in while facing catches up.
                    velZ = gaitSpeed;
                }
            }

            OnLocomotionVelocityChanged?.Invoke(velX, velZ, TakeTurn());
        }

        /// <summary>
        /// The animator's <c>Turn</c> from how far the body turned since the last call: the owner's from its own facing as
        /// it publishes its gait, every other peer's from the root it draws, each frame (<c>AnimationOrchestrator</c>). No
        /// peer needs the owner's value sent (body network state Phase 2 S5 removed the <c>NetworkAnimator</c>).
        /// </summary>
        public float TakeTurn()
        {
            float yaw = transform.eulerAngles.y;
            float yawDelta = Mathf.DeltaAngle(_previousYaw, yaw);
            _previousYaw = yaw;
            return Mathf.Clamp(yawDelta / Mathf.Max(0.01f, _turnVelocityScale), -1f, 1f);
        }

        protected bool IsCombatMode()
        {
            return _bodyStateMachine != null
                && _bodyStateMachine.CombatMode.IsCombat();
        }

        /// <summary>
        /// The owner, each frame in a combat stance: the aim from the mouse, sent on (<c>SubmitAim</c>) and given to the
        /// look-at IK; with a gun aimed, the next step turns the body toward its yaw (<see cref="ResolveFacing"/>).
        /// </summary>
        protected void SampleCombatAim()
        {
            _hasCombatAim = IsCombatMode() && TryGetCombatAim(out _combatAimYaw, out float pitch, out Vector3 aimPoint)
                && SubmitCombatAim(_combatAimYaw, pitch, aimPoint);
        }

        private bool SubmitCombatAim(float yaw, float pitch, Vector3 aimPoint)
        {
            _bodyStateMachine?.SubmitAim(yaw, pitch);
            GetComponent<HumanoidIkController>()?.SetCombatAimPoint(aimPoint);
            return true;
        }

        /// <summary>The owner has no aim to turn to (it can't move, or lies ragdolled).</summary>
        protected void ClearCombatAim() => _hasCombatAim = false;

        /// <summary>
        /// Camera mouse ray used for combat aim and zone reticle (same ray connect damage should use).
        /// </summary>
        public bool TryGetCombatAimRay(out Ray aimRay, out Vector3 aimPoint)
        {
            aimRay = default;
            aimPoint = Position;

            if (_camera == null)
            {
                _camera = SubSystems.Get<CameraSubSystem>().PlayerCamera;
            }

            if (_camera == null || Mouse.current == null)
            {
                return false;
            }

            Camera cam = _camera.GetComponent<Camera>();
            if (cam == null)
            {
                return false;
            }

            aimRay = cam.ScreenPointToRay(Mouse.current.position.ReadValue());
            const float maxDistance = 100f;
            const float fallbackDistance = 20f;

            if (!TryResolveAimPoint(aimRay, maxDistance, fallbackDistance, out aimPoint))
            {
                return false;
            }

            return aimRay.direction.sqrMagnitude >= 0.0001f;
        }

        /// <summary>
        /// Resolves combat aim from the camera mouse ray (3D hit or fallback distance), no higher than
        /// <see cref="_maxAimHeightAboveFeet"/>. Body yaw uses the planar component; pitch is elevation to the aim point.
        /// </summary>
        public bool TryGetCombatAim(out float yaw, out float pitch, out Vector3 aimPoint)
        {
            yaw = 0f;
            pitch = 0f;
            aimPoint = Position;

            if (!TryGetCombatAimRay(out Ray ray, out aimPoint))
            {
                return false;
            }

            aimPoint.y = Mathf.Min(aimPoint.y, Position.y + _maxAimHeightAboveFeet);

            Vector3 eye = Position + Vector3.up * 1.5f;
            Vector3 toAim = aimPoint - eye;
            if (toAim.sqrMagnitude < 0.0001f)
            {
                return false;
            }

            Vector3 flat = toAim;
            flat.y = 0f;
            if (flat.sqrMagnitude < 0.01f)
            {
                flat = Vector3.ProjectOnPlane(ray.direction, Vector3.up);
                if (flat.sqrMagnitude < 0.01f)
                {
                    return false;
                }
            }

            yaw = Quaternion.LookRotation(flat).eulerAngles.y;
            float flatMag = flat.magnitude;
            pitch = Mathf.Clamp(Mathf.Atan2(toAim.y, flatMag) * Mathf.Rad2Deg, -60f, 60f);
            return true;
        }

        private bool TryResolveAimPoint(Ray ray, float maxDistance, float fallbackDistance, out Vector3 aimPoint)
        {
            // You hit what is highlighted under the cursor. The highlight picks by what is drawn, so a wall mount wins over
            // the full-tile collider of the wall it sits in, which a physics ray reaches first (an APC, a light bulb).
            if (TryAimAtHighlighted(ray, maxDistance, out aimPoint))
            {
                return true;
            }

            aimPoint = ray.GetPoint(fallbackDistance);
            RaycastHit[] hits = Physics.RaycastAll(ray, maxDistance, StationBounds.WithoutCeiling(Physics.DefaultRaycastLayers), QueryTriggerInteraction.Ignore);
            if (hits.Length == 0)
            {
                return true;
            }

            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (RaycastHit hit in hits)
            {
                if (hit.transform != null && hit.transform.IsChildOf(transform))
                {
                    continue;
                }

                aimPoint = hit.point;
                return true;
            }

            return true;
        }

        /// <summary>
        /// The point under the cursor on the highlighted object's own colliders (the selection pick), unless nothing is
        /// highlighted, it is this body, the cursor ray misses it, or it is out of range. The server still traces from the
        /// eyes to this point. The highlight can lag the cursor or pick a pixel past the collider (a wall's edge over the
        /// floor): the selection's fallback, the collider's point nearest the camera, is the top of the wall, and the body
        /// would pitch up at the sky, so a miss goes to the physics ray instead.
        /// </summary>
        private bool TryAimAtHighlighted(Ray ray, float maxDistance, out Vector3 aimPoint)
        {
            aimPoint = default;
            if (!SubSystems.TryGet(out SelectionSubSystem selection)
                || !selection.TryGetCurrentSelectable(out Selectable highlighted)
                || highlighted == null
                || highlighted.transform.IsChildOf(transform)
                || !SelectionTargetUtility.TryRaycastSelectable(ray, highlighted, out aimPoint, out _))
            {
                return false;
            }

            return (aimPoint - ray.origin).sqrMagnitude <= maxDistance * maxDistance;
        }

        protected virtual float FilterSpeed()
        {
            return IsRunning ? RunAnimatorValue : WalkAnimatorValue;
        }

        /// <summary>
        /// Toggles your movement between run/walk (Caps Lock); holding Run (Space) runs on top of it
        /// </summary>
        protected void HandleToggleRun(InputAction.CallbackContext context)
        {
            _isRunning = !_isRunning;
        }

        protected void OnSpeedChanged(float speed)
        {
            OnSpeedChangeEvent?.Invoke(speed);
        }
    }

}
