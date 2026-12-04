using Coimbra.Services.Events;
using Coimbra.Services.PlayerLoopEvents;
using FishNet.Object.Prediction;
using FishNet.Transporting;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using SS3D.Systems.Stamina;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Predicted walking (Documents/architecture/2026-12_body-network-state.md Phase 4, P4.2). Each tick the owner turns its
    /// keys, camera and mouse into a <see cref="BodyMoveReplicate"/> and steps the body with it; the server steps the same
    /// input, and its result comes back as a <see cref="BodyMoveReconcile"/> the owner replays from (FishNet prediction v2,
    /// state forwarding off: no other client gets the input). Watchers see the server's root through the body's timeline.
    /// <para>
    /// Floating, wind, a blast's shove and a throw's recoil are the step's (P4.4): the server decides floating from its map
    /// and takes each push at a tick, and the reconcile carries them (<see cref="BodyPushStep"/>). Until P4.5 moves them
    /// into the step, other movers (a drag, the Downed fall, a get-up) still move the root on the owner. The next input
    /// carries where they left it (<see cref="BodyMoveFlags.HasRoot"/>), and the server takes it only while it knows such a
    /// mover is at work
    /// (<see cref="OuterRootPermit"/>). A root it doesn't take, a cheat, is corrected on the owner.
    /// </para>
    /// </summary>
    public partial class HumanoidLivingController
    {
        private readonly OuterRootPermit _outerRootPermit = new();
        private Ragdoll _ragdoll;
        private TickHandlers _ticks;

        /// <summary>Where the last step, its own or a replay, left the root: anything else moved it since.</summary>
        private Vector3 _steppedPosition;
        private Quaternion _steppedRotation = Quaternion.identity;

        /// <summary>Owner: what another mover did to the root since the last step, kept across a reconcile that rewrites it.</summary>
        private Vector3 _outerOffset;
        private Quaternion _outerTurn = Quaternion.identity;
        private bool _reconciled;

        private readonly ServerMoveInputs _serverInputs = new();
        private readonly ServerBodyPushes _serverPushes = new();

        /// <summary>Owner: a get-up's drift for the next input (<see cref="BodyMoveFlags.Drift"/>).</summary>
        private Vector3? _ownerDrift;

        /// <summary>Server: a step ran this tick, for the owner's motion sample of <see cref="_serverStepMotionTick"/>.</summary>
        private bool _serverStepped;
        private uint _serverStepMotionTick;

        /// <summary>The planar velocity of the last step, m/s, on the owner and on the server: what ranged spread reads.</summary>
        public Vector3 StepVelocity { get; private set; }

        /// <summary>This peer steps the body: its owner, and the server for a body someone owns.</summary>
        private bool StepsHere => IsOwner || (IsServerInitialized && Owner.IsValid);

        private Ragdoll BodyRagdoll => _ragdoll != null ? _ragdoll : _ragdoll = GetComponent<Ragdoll>();

        /// <summary>The root is a ragdoll's: its pose places it, and no step or reported root moves it.</summary>
        private bool RootIsRagdolls => BodyRagdoll != null && BodyRagdoll.IsRagdollPhase;

        public override void OnStartNetwork()
        {
            base.OnStartNetwork();
            if (_characterController == null)
            {
                _characterController = GetComponent<CharacterController>();
            }

            if (_characterController != null)
            {
                // Soft contact (Decision 21): bodies don't block each other in the step.
                _characterController.excludeLayers = BodySoftContact.ExcludedLayers;
            }

            _ticks ??= new TickHandlers(HandlePreTick, HandleTick, HandlePostTick);
            SubscribeTicks(true);
            ResetPrediction();
        }

        public override void OnStopNetwork()
        {
            SubscribeTicks(false);
            if (this != null) _rootSmoother.Stop(transform); // a death destroyed it, but FishNet still stops it
            base.OnStopNetwork();
        }

        /// <summary>A death destroys this component on a live body (<c>Human.RpcDestroyComponents</c>): no OnStopNetwork comes.</summary>
        protected override void OnDestroyed()
        {
            _ticks?.Set(null);
            BodySoftContact.Bodies.Remove(this);
            base.OnDestroyed();
        }

        /// <summary>On or off FishNet's ticks and the soft-contact list.</summary>
        private void SubscribeTicks(bool on)
        {
            BodySoftContact.Bodies.Remove(this);
            if (_ticks.Set(on ? TimeManager : null))
            {
                BodySoftContact.Bodies.Add(this);
            }
        }

        /// <summary>A new owner: nothing learned from the last one carries over.</summary>
        private void ResetPrediction()
        {
            // FishNet still calls ownership changes on this component after a death destroyed it.
            if (this == null) return;
            _outerRootPermit.Reset();
            _serverInputs.Reset();
            _serverPushes.Reset();
            _ownerDrift = null;
            _serverStepped = false;
            _rootSmoother.Stop(transform);
            RememberStepped();
        }

        /// <summary>The server put the body here (a placement, a rescue): the server's step already starts from it, so it isn't reported.</summary>
        public void TakeServerMove() => RememberStepped();

        /// <summary>Server: where the step left the body; a host draws a remote one behind it, so ground checks read this.</summary>
        private Vector3 ServerRoot => StepsHere && !IsOwner ? _steppedPosition : transform.position;

        /// <summary>
        /// Server, after the tick: whether a step ran, and the owner's tick it stepped (its motion sample of that tick carries the
        /// aim drawn with this root). Clears it.
        /// </summary>
        internal bool TakeServerStep(out uint motionTick)
        {
            motionTick = _serverStepMotionTick;
            bool stepped = _serverStepped && _serverInputs.HasInput;
            _serverStepped = false;
            return stepped;
        }

        /// <summary>Before the tick and any reconcile: the root goes back to the stepped pose, keeping another mover's.</summary>
        private void HandlePreTick()
        {
            if (!StepsHere)
            {
                return;
            }

            _rootSmoother.BeginStep(transform);
            _reconciled = false;
            if (IsOwner)
            {
                _outerOffset = transform.position - _steppedPosition;
                _outerTurn = transform.rotation * Quaternion.Inverse(_steppedRotation);
            }
        }

        /// <summary>Once per tick: the owner makes its input, and the owner and the server step it.</summary>
        private void HandleTick()
        {
            _serverStepped = false;
            if (!StepsHere)
            {
                _rootSmoother.Stop(transform);
                return;
            }

            BodyMoveReplicate input = default;
            if (IsOwner)
            {
                if (_reconciled)
                {
                    CarryOuterMove();
                }

                input = OwnerMoveInput();
            }
            else
            {
                ServerWatchOuterMovers();
            }

            Move(input);
            if (RootIsRagdolls || !enabled)
            {
                _rootSmoother.Stop(transform);
            }
            else
            {
                _rootSmoother.EndStep(transform);
            }
        }

        private void HandlePostTick()
        {
            if (StepsHere)
            {
                CreateReconcile();
            }
        }

        /// <summary>
        /// Server, each frame, for a body an owner steps: the root drawn where the body's timeline shows it at the render tick,
        /// as a watcher sees it, so the aim and one-shots drawn on that clock match it (<see cref="BodyTimeline"/>).
        /// </summary>
        internal void DrawServerRoot(Vector3 position, Quaternion rotation)
        {
            if (StepsHere && !IsOwner)
            {
                _rootSmoother.DrawAt(transform, position, rotation);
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

        /// <summary>Owner: a reconcile rewrote the root, so what another mover did since the last step goes back on top.</summary>
        private void CarryOuterMove()
        {
            if (_outerOffset.sqrMagnitude < 1e-12f && _outerTurn == Quaternion.identity)
            {
                return;
            }

            transform.SetPositionAndRotation(transform.position + _outerOffset, _outerTurn * transform.rotation);
            Physics.SyncTransforms();
        }

        /// <summary>
        /// Owner: this tick's input. Gravity, the walk and the float are the replicate's step; the input reports where any other
        /// mover left the root.
        /// </summary>
        private BodyMoveReplicate OwnerMoveInput()
        {
            BodyMoveReplicate input = new() { MotionTick = TimeManager.Tick };
            if (!enabled || !PrepareOwnerMovement())
            {
                // The body can't move: the walk eases to rest.
            }
            else if (_healthController != null && BodyPresentationIntent.FromSnapshot(_healthController.Snapshot).IsRagdolled())
            {
                Input = Vector2.zero;
                TargetMovement = Vector3.zero;
                IntendedMovement = Vector3.zero;
                input.Flags = BodyMoveFlags.Halt;
            }
            else if (BodyRagdoll == null || !BodyRagdoll.Presentation.IsRagdolled())
            {
                FillWalkInput(ref input);
            }

            if (transform.position != _steppedPosition || transform.rotation != _steppedRotation)
            {
                input.Flags |= BodyMoveFlags.HasRoot;
                input.RootOffset = transform.position - _steppedPosition;
                input.RootYaw = transform.eulerAngles.y;
            }

            if (_ownerDrift.HasValue)
            {
                input.Flags |= BodyMoveFlags.Drift;
                input.Drift = _ownerDrift.Value;
                _ownerDrift = null;
            }

            return input;
        }

        /// <summary>Owner: the keys, the run toggle and the facing. Whether they walk or push off is the step's floating.</summary>
        private void FillWalkInput(ref BodyMoveReplicate input)
        {
            bool floating = _move.Floating;
            // Avoid publishing walk Speed while floating (it would clear Floating via the gait).
            ProcessPlayerInput(publishSpeed: !floating);
            if (BodyStateMachine != null && BodyStateMachine.Snapshot.IsBeingDragged)
            {
                if (BodyRagdoll != null && BodyRagdoll.IsDowned)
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

            input.Facing = ResolveFacing(!floating && Input.magnitude != 0, out float facingYaw);
            input.FacingYaw = facingYaw;
            input.Flags |= BodyMoveFlags.Walks | (!floating && OwnerHasNoFloor() ? BodyMoveFlags.NoGravity : BodyMoveFlags.None);
            if (base.IsRunning)
            {
                input.Flags |= BodyMoveFlags.Run;
            }

            if (FacesAim)
            {
                input.Flags |= BodyMoveFlags.FacesAim;
            }

            input.Intent = InputToWorld(Input);
        }

        /// <summary>
        /// Owner: its map is still arriving (support unknown) and no floor collider is under it yet, so it walks without
        /// gravity rather than fall through. With colliders there it walks on, as holding forever soft-locks a spawn.
        /// </summary>
        private bool OwnerHasNoFloor()
        {
            if (HumanoidSpaceSupport.GetSupportFor(this, transform.position) != HumanoidSupportState.Unknown)
            {
                return false;
            }

            ApplyCharacterControllerOwnership();
            return !BodyGround.HasFloorUnder(_characterController, transform.position);
        }

        /// <summary>Server: while it knows something besides the step moves an owner's body, it takes the root the owner reports.</summary>
        private void ServerWatchOuterMovers()
        {
            bool moved = !enabled
                || (BodyStateMachine != null && BodyStateMachine.Snapshot.IsBeingDragged)
                || (BodyRagdoll != null && (BodyRagdoll.Presentation != BodyPresentationState.Locomotion || BodyRagdoll.IsRagdollPhase));
            if (moved)
            {
                _outerRootPermit.Open(Time.time);
            }
        }

        /// <summary>
        /// One movement step, on the owner (ticked and replayed) and on the server: a reported root, then gravity and the walk,
        /// or the walk easing to rest. The same input from the same state gives the same step on both.
        /// </summary>
        [Replicate]
        private void Move(BodyMoveReplicate input, ReplicateState state = ReplicateState.Invalid, Channel channel = Channel.Unreliable)
        {
            if (!StepsHere)
            {
                return;
            }

            bool server = !IsOwner;
            if (server)
            {
                input = _serverInputs.Take(input, state.ContainsCreated());
            }

            float deltaTime = (float)TimeManager.TickDelta;
            // From where the last step left the root: on the owner's tick another mover may already have moved it, by the
            // offset the input reports.
            Vector3 start = _steppedPosition;
            float sprint = 0f;
            bool sideEffects = IsOwner && !state.ContainsReplayed();
            if (enabled && !RootIsRagdolls)
            {
                if (input.Has(BodyMoveFlags.HasRoot))
                {
                    // The facing is the owner's to set; the move only while the server knows why it moved.
                    bool taken = !server || _outerRootPermit.Allows(input.RootOffset, Time.time);
                    transform.SetPositionAndRotation(taken ? start + input.RootOffset : transform.position, Quaternion.Euler(0f, input.RootYaw, 0f));
                    Physics.SyncTransforms();
                }

                TakePushes(input, server, deltaTime);
                if (input.Has(BodyMoveFlags.Halt))
                {
                    ResetMove();
                }
                else if (input.Has(BodyMoveFlags.Walks) && (!server || ServerMayWalk()) && (server || _characterController.enabled))
                {
                    sprint = _move.Floating ? FloatStep(input, sideEffects, deltaTime) : WalkStep(input, server, sideEffects, deltaTime);
                }
                else
                {
                    RestStep(input, sideEffects, deltaTime);
                }

                if (!_move.Floating)
                {
                    PushStep(deltaTime);
                }
            }

            BodyExertion.Step(_staminaController, sprint, deltaTime);
            Vector3 moved = transform.position - start;
            StepVelocity = new Vector3(moved.x, 0f, moved.z) / deltaTime;
            RememberStepped();
            if (server)
            {
                _serverStepped = true;
                _serverStepMotionTick = input.MotionTick;
            }
        }

        /// <summary>
        /// The pushes this step: the server decides floating from its map and puts in its wind and what arrived since its last
        /// step; the owner steps on from the reconcile's, holding the wind. Both add a get-up's drift the owner reported.
        /// </summary>
        private void TakePushes(in BodyMoveReplicate input, bool server, float deltaTime)
        {
            Vector3 windTarget = _move.Wind;
            if (IsServerInitialized)
            {
                if (BodyRagdoll == null || !BodyRagdoll.Presentation.IsRagdolled())
                {
                    bool running = RunsWith(input.Has(BodyMoveFlags.Run));
                    bool floating = HumanoidSpaceSupport.GetSupportFor(this, transform.position) == HumanoidSupportState.Unsupported;
                    BodyPushStep.SetFloating(ref _move, floating, WalkVelocity(input.Has(BodyMoveFlags.FacesAim), running));
                    BodyStateMachine?.SetFloating(_move.Floating);
                }

                windTarget = BodyRagdoll != null ? BodyRagdoll.ServerWindTarget : Vector3.zero;
                _serverPushes.ApplyTo(ref _move, RunSpeed);
            }

            if (input.Has(BodyMoveFlags.Drift) && (!server || _outerRootPermit.IsOpen(Time.time)))
            {
                _move.CoastVelocity = ZeroGravityRules.AddImpulse(_move.CoastVelocity, input.Drift, RunSpeed);
            }

            BodyPushStep.FollowWind(ref _move, windTarget, deltaTime);
        }

        /// <summary>
        /// Floating: within reach held keys push off and none brake, the wind drags the coast along, and the body coasts. The
        /// walk eases to rest without moving it, and it turns only to an aim. Never sprints.
        /// </summary>
        private float FloatStep(in BodyMoveReplicate input, bool sideEffects, float deltaTime)
        {
            MoveController(BodyPushStep.Float(ref _move, input.Intent, HasStructureInReach(), WalkSpeed, WalkAcceleration, RunSpeed, deltaTime));
            RestStep(input, sideEffects, deltaTime);
            if (sideEffects)
            {
                IntendedMovement = Vector3.zero;
                PublishLocomotionVelocity(Vector3.zero, 0f);
            }

            return 0f;
        }

        /// <summary>Wind and a blast's shove move an upright body (one lying ragdolled feels them in its bones, on the owner).</summary>
        private void PushStep(float deltaTime)
        {
            Vector3 push = BodyPushStep.TakePush(ref _move, true, deltaTime);
            if (BodyRagdoll == null || BodyRagdoll.TakesUprightPushes)
            {
                MoveController(push);
            }
        }

        /// <summary>One controller move; the server's controller is on only for it, so it never blocks a raycast or a teleport.</summary>
        private void MoveController(Vector3 motion)
        {
            if (motion.sqrMagnitude < 1e-10f)
            {
                return;
            }

            bool wasEnabled = _characterController.enabled;
            _characterController.enabled = true;
            _characterController.Move(motion);
            _characterController.enabled = wasEnabled;
            _move.Position = transform.position;
        }

        /// <summary>Server: the body may walk now (it isn't held, lying or ragdolled).</summary>
        private bool ServerMayWalk() => (BodyStateMachine == null || BodyStateMachine.Capabilities.CanMove)
            && !(_healthController != null && BodyPresentationIntent.FromSnapshot(_healthController.Snapshot).IsRagdolled())
            && (BodyRagdoll == null || !BodyRagdoll.Presentation.IsRagdolled());

        /// <summary>
        /// Gravity, then the walk: <see cref="BodyMoveStep"/> eases the movement toward the input and turns the body, and the
        /// controller moves it. Facing where it goes (Peaceful, not dragging), the movement turns with the heading, so the body
        /// turns round in an arc; strafing (a combat stance, a throw's aim) or pulling a body, it doesn't
        /// (<see cref="MovementInertia"/>). The server's controller is on only for its step, so it never blocks a raycast or
        /// a teleport between steps. Returns how hard the body sprinted (<see cref="SprintExertion.DrainFraction"/>).
        /// </summary>
        private float WalkStep(in BodyMoveReplicate input, bool server, bool sideEffects, float deltaTime)
        {
            bool wasEnabled = _characterController.enabled;
            _characterController.enabled = true;
            if (server || !input.Has(BodyMoveFlags.NoGravity))
            {
                BodyGround.Step(_characterController, transform, deltaTime);
            }

            bool facesAim = input.Has(BodyMoveFlags.FacesAim);
            bool running = RunsWith(input.Has(BodyMoveFlags.Run));
            Vector3 intent = Vector3.ClampMagnitude(new Vector3(input.Intent.x, 0f, input.Intent.z),
                running ? RunAnimatorValue : WalkAnimatorValue);
            BodyMoveInput step = new()
            {
                Intent = intent,
                TurnsWithHeading = !facesAim && !IsDragging,
                Facing = input.Facing,
                FacingYaw = input.FacingYaw,
            };

            float worldSpeedPerGait = WorldSpeedPerGaitFor(facesAim, running);
            _move.Position = transform.position;
            _move.Rotation = transform.rotation;
            Vector3 walk = BodyMoveStep.Plan(ref _move, step, _movementFeel, _combatRotationLerpMultiplier, worldSpeedPerGait, deltaTime);
            transform.rotation = _move.Rotation;
            Vector3 before = transform.position;
            _characterController.Move(walk + BodySoftContact.PushOn(this, transform.position, 2f * _characterController.radius) * deltaTime);
            BodyMoveStep.Settle(ref _move, walk, transform.position - before, deltaTime);
            _move.Position = transform.position;
            _characterController.enabled = wasEnabled;
            float sprint = BodyExertion.DrainFraction(intent, running, _move.MovedShare, WalkAnimatorValue, RunAnimatorValue);
            if (!sideEffects)
            {
                return sprint;
            }

            IntendedMovement = intent;
            WorldSpeedPerGait = worldSpeedPerGait;
            TargetMovement = _move.Movement;
            MovedShare = _move.MovedShare;
            PlaceMovementTarget();
            // Eased magnitude, not the gait target: animation and world speed ramp together (scaled to the share actually
            // moved, see MovedShare).
            PublishLocomotionVelocity(TargetMovement, TargetMovement.magnitude);
            return sprint;
        }

        /// <summary>No walk this tick (a float, or the body can't move): the walk eases to rest, and the body turns only to an aim.</summary>
        private void RestStep(in BodyMoveReplicate input, bool sideEffects, float deltaTime)
        {
            BodyMoveInput rest = new() { Facing = input.Facing, FacingYaw = input.FacingYaw };
            _move.Rotation = transform.rotation;
            BodyMoveStep.Plan(ref _move, rest, _movementFeel, _combatRotationLerpMultiplier, 0f, deltaTime);
            transform.rotation = _move.Rotation;
            _move.Position = transform.position;
            if (sideEffects)
            {
                TargetMovement = _move.Movement;
                PlaceMovementTarget();
            }
        }

        /// <summary>Whether another walker drifts away from this body: it stands (a lying body is walked over).</summary>
        internal bool StandsForContact => isActiveAndEnabled
            && (BodyRagdoll == null || BodyRagdoll.Presentation == BodyPresentationState.Locomotion);

        private void RememberStepped()
        {
            _steppedPosition = transform.position;
            _steppedRotation = transform.rotation;
        }

        public override void CreateReconcile()
        {
            ReconcileMove(new BodyMoveReconcile
            {
                Position = transform.position,
                Rotation = transform.rotation,
                Movement = _move.Movement,
                Inertia = _move.Inertia,
                ThrowTurnRate = _move.ThrowTurnRate,
                MovedShare = _move.MovedShare,
                Floating = _move.Floating,
                CoastVelocity = _move.CoastVelocity,
                Wind = _move.Wind,
                Shove = _move.Shove,
                Exertion = BodyExertion.Save(_staminaController),
            });
        }

        /// <summary>Owner: the server's step at a past tick; FishNet replays the owner's inputs since from here.</summary>
        [Reconcile]
        private void ReconcileMove(BodyMoveReconcile data, Channel channel = Channel.Unreliable)
        {
            if (!IsOwner || IsServerInitialized || !enabled || RootIsRagdolls)
            {
                return;
            }

            _move.Movement = data.Movement;
            _move.Inertia = data.Inertia;
            _move.ThrowTurnRate = data.ThrowTurnRate;
            _move.MovedShare = data.MovedShare;
            _move.Floating = data.Floating;
            _move.CoastVelocity = data.CoastVelocity;
            _move.Wind = data.Wind;
            _move.Shove = data.Shove;
            BodyExertion.Load(_staminaController, data.Exertion);
            transform.SetPositionAndRotation(data.Position, data.Rotation);
            Physics.SyncTransforms();
            RememberStepped();
            _reconciled = true;
        }
    }
}
