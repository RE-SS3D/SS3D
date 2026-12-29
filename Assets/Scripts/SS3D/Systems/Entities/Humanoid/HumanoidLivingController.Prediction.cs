using FishNet.Object.Prediction;
using FishNet.Transporting;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Driving;
using SS3D.Systems.Health;
using SS3D.Systems.Shuttles;
using SS3D.Systems.Stamina;
using UnityEngine;
#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Predicted walking (Documents/architecture/systems/body-network.md Phase 4, P4.2). Each tick the owner turns its
    /// keys, camera and mouse into a <see cref="BodyMoveReplicate"/> and steps the body with it; the server steps the same
    /// input, and its result comes back as a <see cref="BodyMoveReconcile"/> the owner replays from (FishNet prediction v2,
    /// state forwarding off: no other client gets the input). Watchers see the server's root through the body's timeline.
    /// <para>
    /// Floating, wind, a blast's shove and a throw's recoil are the step's (P4.4): the server decides floating from its map
    /// and takes each push at a tick, and the reconcile carries them (<see cref="BodyPushStep"/>). The movers the owner
    /// doesn't control are the server's alone (P4.5): its step pulls a dragged body on its controller, and the owner sees it
    /// when the reconcile brings it. The owner never reports a root: one it
    /// moved itself (a cheat, its own get-up) is corrected when the reconcile comes. The server simulates every ragdoll
    /// (Phase 5), so its root follows its own pose while the body lies, and its step goes on from there.
    /// </para>
    /// </summary>
    public partial class HumanoidLivingController
    {
        private readonly BodyWindSeen _windSeen = new();
        private Ragdoll _ragdoll;
        private TickHandlers _ticks;
        private GridRider _rider;

        private bool _carried; // this step put a stowed body where its holder is, or a belt took one getting up along
        private float _roseCarriedAt = float.NegativeInfinity; // when a belt last took it along getting up: the server's is further on by what it lagged
        private SeatPhase _seenSeatPhase; // owner: seat phase on the last tick; a change on a running belt lags behind the server
        private float _seatChangedAt = float.NegativeInfinity;
        private bool _spendsGear; // this step is the server's own, not a replay: it may spend gear
        /// <summary>Where the last step, its own or a replay, left the root: anything else moved it since.</summary>
        private Vector3 _steppedPosition;

        private readonly ServerMoveInputs _serverInputs = new();
        private readonly ServerBodyPushes _serverPushes = new();

        /// <summary>Server teleports so far (<see cref="BodyMoveReconcile.Teleports"/>), wrapping; on the owner, the last one taken.</summary>
        private byte _teleports;

        /// <summary>Server: a step ran this tick, for the owner's motion sample of <see cref="_serverStepMotionTick"/>.</summary>
        private bool _serverStepped;
        private uint _serverStepMotionTick;

        /// <summary>Server: the owner's tick (its <c>LocalTick</c>) of the last input stepped (<see cref="ReachLead"/>).</summary>
        internal uint ServerStepInputTick { get; private set; }

        /// <summary>The planar velocity of the last step, m/s, on the owner and on the server: what ranged spread reads.</summary>
        public Vector3 StepVelocity { get; private set; }

        /// <summary>
        /// This peer steps the body: its owner, and the server for a body someone owns. Not one a host despawned and still holds,
        /// off. Not once a death destroyed this component (<c>Human.RpcDestroyComponents</c>): FishNet keeps it among the
        /// corpse's prediction behaviours and still replays <see cref="Move"/> on it, and <c>gameObject</c> would throw.
        /// </summary>
        private bool StepsHere => this != null && gameObject.activeInHierarchy && (IsOwner || (IsServerInitialized && Owner.IsValid));

        /// <summary>Server: nobody owns the body, so it takes the step of <see cref="UnownedStep"/>, whether this component is on or not.</summary>
        private bool StepsUnowned => this != null && gameObject.activeInHierarchy && IsServerInitialized && !Owner.IsValid;

        private Ragdoll BodyRagdoll => _ragdoll != null ? _ragdoll : _ragdoll = GetComponent<Ragdoll>();

        /// <summary>Owner: the server has the body down (<see cref="BodyMoveReconcile.Down"/>), and its collapse doesn't show here yet.</summary>
        internal bool HeldDownByServer { get; private set; }

        /// <summary>
        /// The root is a ragdoll's, or the server's while it has the body down, or whatever the body is stowed in moves it:
        /// no step does.
        /// </summary>
        private bool RootIsRagdolls => (BodyRagdoll != null && BodyRagdoll.IsRagdollPhase) || HeldDownByServer
            || StowRegistry.IsStowed(gameObject);

        /// <summary>The step moves the root this tick: the walk is on and no ragdoll holds the root.</summary>
        private bool StepMovesRoot => !RootIsRagdolls && enabled;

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

            _rider = GridRider.Of(gameObject, CarriedByGrid);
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
            if (_rider != null) _rider.Carried -= CarriedByGrid;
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
            _serverInputs.Reset();
            _serverPushes.Reset();
            _serverStepped = false;
            HeldDownByServer = false;
            _seenSeatPhase = SeatPhase.Empty;
            _seatChangedAt = float.NegativeInfinity;
            _rootSmoother.Stop(transform);
            RememberStepped();
        }

        /// <summary>Server (<see cref="BodyMover"/>): the body stands here at rest; the count makes the owner snap to it.</summary>
        internal void ServerTeleport(Vector3 position, Quaternion rotation)
        {
            BodyMover.Place(transform, position, rotation);
            BodyMoveStep.Teleport(ref _move, position, rotation);
            _teleports++;
            _rootSmoother.Stop(transform);
            RememberStepped();
        }

        /// <summary>Server: where the step left the body; a host draws a remote one behind it, so ground checks read this.</summary>
        internal Vector3 ServerRoot => (StepsHere && !IsOwner) || (StepsUnowned && _rootSmoother.IsEasing) ? _steppedPosition : transform.position;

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
            if (StepsHere || StepsUnowned)
            {
                _rootSmoother.BeginStep(transform);
            }
        }

        /// <summary>Once per tick: the owner makes its input, and the owner and the server step it.</summary>
        private void HandleTick()
        {
            _serverStepped = false;
            if (!StepsHere)
            {
                bool moved = StepsUnowned && UnownedStep.Take(transform, _characterController, BodyRagdoll, _serverPushes, ref _move, (float)TimeManager.TickDelta);
                RememberStepped();
                if (moved) _rootSmoother.EndStep(transform);
                else _rootSmoother.Stop(transform);
                return;
            }

            BodyMoveReplicate input = default;
            if (IsOwner)
            {
                SeatPhase phase = SeatRegistry.TryGetSeatOf(gameObject, out ISeat seat) ? seat.Phase : SeatPhase.Empty;
                if (phase != _seenSeatPhase || (phase != SeatPhase.Empty && phase != SeatPhase.Seated))
                {
                    _seenSeatPhase = phase;
                    _seatChangedAt = Time.time;
                }

                input = OwnerMoveInput();
                BodyGridFrame.ToGrid(ref input, _rider);
                if (Time.time - Mathf.Max(_rider.ChangedAt, Mathf.Max(_roseCarriedAt, _seatChangedAt)) < 1f) _rootSmoother.Absorb(transform);
            }

            Move(input);
            if (_carried && BodyRagdoll != null && BodyRagdoll.IsGettingUp) _roseCarriedAt = Time.time;
            if (StepMovesRoot || _carried) _rootSmoother.EndStep(transform);
            else _rootSmoother.Stop(transform);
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

        /// <summary>
        /// Each frame, after the tick: the owner's root drawn between its last two steps (<see cref="OwnerRootDraw"/>), and on a
        /// host that of a body nobody owns.
        /// </summary>
        internal void DrawOwnerRoot()
        {
            if ((IsOwner || (IsClientStarted && StepsUnowned)) && TimeManager != null)
            {
                _rootSmoother.Draw(transform, (float)TimeManager.GetTickPercentAsDouble(), Time.deltaTime, _rider.GridId);
            }
        }

        /// <summary>
        /// Owner: this tick's input. Gravity, the walk and the float are the replicate's step; a root another mover left
        /// isn't reported, so the reconcile corrects it.
        /// </summary>
        private BodyMoveReplicate OwnerMoveInput()
        {
            BodyMoveReplicate input = new() { MotionTick = TimeManager.Tick, SeenTick = TimeManager.LastPacketTick.LastRemoteTick };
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

            return input;
        }

        /// <summary>Owner: the keys, the run toggle and the facing. Whether they walk or push off is the step's floating.</summary>
        private void FillWalkInput(ref BodyMoveReplicate input)
        {
            bool floating = _move.Floating;
            // Avoid publishing walk Speed while floating (it would clear Floating via the gait).
            ProcessPlayerInput(publishSpeed: !floating);
            if (BodyDraggable.OwnerHoldsStill(BodyStateMachine, BodyRagdoll, Input)) Input = Vector2.zero;

            // A float's keys only push off: its drift moves it, so it faces that. Nobody chose the drift, so a held facing or look outlasts it.
            bool moves = floating && !JetpackThrusts ? ZeroGravityRules.FacesDrift(_move.CoastVelocity) && !IsFacingHeld && !IsFacingLook : Input.magnitude != 0;
            input.Facing = ResolveFacing(moves, out float facingYaw);
            input.FacingYaw = facingYaw;
            input.Flags |= BodyMoveFlags.Walks | (!floating && OwnerHasNoFloor() ? BodyMoveFlags.NoGravity : BodyMoveFlags.None);
            if (base.IsRunning)
            {
                input.Flags |= BodyMoveFlags.Run | (RunKeyHeld ? BodyMoveFlags.Brake : BodyMoveFlags.None);
            }

            input.Flags |= FacesAim ? BodyMoveFlags.FacesAim : Strafes ? BodyMoveFlags.FacesSwing : BodyMoveFlags.None;

            // A drunk's path strays from where they steer: in the input, so the owner and the server step the same walk.
            float drunk = floating || _healthController == null ? 0f : _healthController.Snapshot.Drunk;
            input.Intent = Drunkenness.Stray(InputToWorld(Input), drunk, Time.time);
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

        /// <summary>
        /// Server: the movers the owner doesn't control, after the walk: a drag's pull on a body on its controller, toward
        /// where the dragger's step left it (<see cref="BodyDraggable.TryServerPull"/>).
        /// </summary>
        private void ServerOnlyMovers(float deltaTime)
        {
            if (TryGetComponent(out BodyDraggable draggable) && draggable.TryServerPull(deltaTime, out Vector3 pull))
            {
                MoveController(pull);
            }
        }

        /// <summary>
        /// One movement step, on the owner (ticked and replayed) and on the server: the pushes, then gravity and the walk, or the
        /// walk easing to rest. The same input from the same state gives the same step on both. The server then adds the movers
        /// that are its alone (<see cref="ServerOnlyMovers"/>).
        /// </summary>
        [Replicate]
        private void Move(BodyMoveReplicate input, ReplicateState state = ReplicateState.Invalid, Channel channel = Channel.Unreliable)
        {
            if (!StepsHere)
            {
                return;
            }

            bool server = !IsOwner;
            uint doorSeenTick = input.SeenTick;
            if (server)
            {
                input = _serverInputs.Take(input, state.ContainsCreated(), (float)TimeManager.TickDelta);
                // An older seen tick only holds a door shut longer, so doors cap from above only: a laggy player stays in step with their own client.
                doorSeenTick = System.Math.Min(input.SeenTick, TimeManager.Tick);
                input.SeenTick = BodyMoveReplicate.BoundSeenTick(input.SeenTick, TimeManager.Tick);
            }

            BodyGridFrame.ToWorld(ref input);
            float deltaTime = (float)TimeManager.TickDelta;
            _carried = StowedStep.Take(transform, BodyRagdoll, ref _move) || (!state.ContainsReplayed() && BodyCarriers.TakeRising(BodyRagdoll, _characterController, IsServerInitialized && IsOwner ? TimeManager.Tick : input.SeenTick, deltaTime, ref _move)); // before start: being carried isn't walking
            if (BodyRagdoll == null || !BodyRagdoll.IsRagdollPhase) BodyGridFrame.Follow(_rider, ref _move, transform.position, deltaTime); // a ragdoll's bones change grids themselves
            Vector3 start = transform.position;
            float sprint = 0f;
            bool sideEffects = IsOwner && !state.ContainsReplayed();
            _spendsGear = IsServerInitialized && !state.ContainsReplayed();
            _stepHungerFactor = _hunger != null ? _hunger.SpeedFactorAt(IsServerInitialized && IsOwner ? TimeManager.Tick : input.SeenTick) : 1f;
            if (!(IsServerInitialized && IsOwner)) BodyStepHolds.Begin(start, doorSeenTick); // the host's own body sees what the server sees
            if (enabled && !RootIsRagdolls)
            {
                TakePushes(input, state.ContainsReplayed(), deltaTime);
                if (SeatedStep.Spins(gameObject, ref _move.SeatSpin) && !input.Has(BodyMoveFlags.Halt))
                {
                    SeatedStep.TakeSpin(transform, input, ref _move, deltaTime);
                    if (sideEffects) ShowStanding();
                }
                else if (input.Has(BodyMoveFlags.Halt))
                {
                    BodyMoveStep.Stop(ref _move);
                }
                else if (SeatRegistry.TryGetVehicle(gameObject, out IVehicle vehicle))
                {
                    VehicleStep.Take(this, vehicle, _characterController, input, ref _move, deltaTime);
                    if (sideEffects) ShowStanding();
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
                    PushStep(input, deltaTime);
                }
            }

            BodyStepHolds.End();
            if (StepMovesRoot)
            {
                if (IsServerInitialized) ServerOnlyMovers(deltaTime);
                PaneStep.Hold(transform, start, ref _move);
            }

            BodyExertion.Step(_staminaController, sprint, deltaTime);
            Vector3 moved = transform.position - start;
            StepVelocity = new Vector3(moved.x, 0f, moved.z) / deltaTime;
            RememberStepped();
            if (server)
            {
                _serverStepped = true;
                _serverStepMotionTick = input.MotionTick;
                ServerStepInputTick = input.GetTick();
                BodyInputCounters.AddStep(Owner, _serverInputs.LastWasStandIn, ReachLead.QueuedInputs(this));
            }
        }

        /// <summary>
        /// The pushes this step: the server decides floating from its map and puts in its wind and what arrived since its last
        /// step (a get-up's drift among them, M15 R2). The owner steps on from the reconcile's, decides floating
        /// only by a grid, and reads its wind from its atmos atlas, so walking into a draught isn't undone a round trip later. Both sides follow the wind as the owner felt
        /// it at the input (<see cref="BodyWindSeen"/>): the server the one it held at the seen tick, a replay the one first read.
        /// </summary>
        private void TakePushes(in BodyMoveReplicate input, bool replayed, float deltaTime)
        {
            Vector3 windTarget = IsServerInitialized ? _move.Wind : _windSeen.OwnerTarget(input.GetTick(), replayed, transform.position, _move.Wind, _evaGear != null && _evaGear.MagbootsAnchored);
            bool running = RunsWith(input.Has(BodyMoveFlags.Run));
            _move.Brace = BodyMoveStep.BraceFor(input.Intent, input.Has(BodyMoveFlags.Walks), running ? RunAnimatorValue : WalkAnimatorValue, WorldSpeedPerGaitFor(input.Has(BodyMoveFlags.FacesAim), running));
            if (IsServerInitialized)
            {
                if (BodyRagdoll == null || !BodyRagdoll.Presentation.IsRagdolled())
                {
                    bool floating = HumanoidSpaceSupport.GetSupportFor(this, transform.position, _evaGear != null && _evaGear.MagbootsGrip) == HumanoidSupportState.Unsupported;
                    BodyPushStep.SetFloating(ref _move, floating, WalkVelocity(input.Has(BodyMoveFlags.FacesAim), running));
                    BodyStateMachine?.SetFloating(_move.Floating, _move.Floating && JetpackThrusts);
                }

                windTarget = _windSeen.ServerTarget(TimeManager.Tick, IsOwner ? TimeManager.Tick : input.SeenTick, BodyRagdoll != null ? BodyRagdoll.ServerWindTarget : Vector3.zero, IsOwner ? null : transform.position, _evaGear != null && _evaGear.MagbootsAnchored);
                _serverPushes.ApplyTo(ref _move, RunSpeed);
            }
            else if (BodyGridFrame.OwnerFloats(_rider, this, transform.position, _evaGear != null && _evaGear.MagbootsGrip) is bool floats) BodyPushStep.SetFloating(ref _move, floats, WalkVelocity(input.Has(BodyMoveFlags.FacesAim), running));

            BodyPushStep.FollowWind(ref _move, windTarget, deltaTime);
        }

        /// <summary>
        /// Floating: within reach held keys push off, the wind drags the coast along, and the body coasts on until something
        /// stops it (<see cref="MoveCoasting"/>). The walk eases to rest without moving it, and it turns to where it drifts, as a
        /// walk does to where it goes, or to an aim. Never sprints. A jetpack flies it (<see cref="ThrustStep"/>). Either way it
        /// stays at the deck's height (<see cref="ZeroGravityRules.SettleToDeck"/>), so doors and walls work on it as on a walker.
        /// </summary>
        private float FloatStep(in BodyMoveReplicate input, bool sideEffects, float deltaTime)
        {
            if (JetpackThrusts)
            {
                ThrustStep(input, sideEffects, deltaTime);
            }
            else
            {
                MoveCoasting(BodyPushStep.Float(ref _move, input.Intent, ZeroGravityReach.IsStructureInReach(transform, _characterController), WalkSpeed, WalkAcceleration, RunSpeed, deltaTime));
                RestStep(input, sideEffects, deltaTime);
                if (ZeroGravityRules.FacesDrift(_move.CoastVelocity))
                {
                    JetpackFlight.Face(ref _move, transform, input.Facing, _move.CoastVelocity, _movementFeel, deltaTime);
                }
            }

            // Apart from the coast's move, which loses speed to what stops it.
            MoveController(Vector3.up * ZeroGravityRules.SettleToDeck(transform.position.y, deltaTime));
            if (sideEffects)
            {
                IntendedMovement = Vector3.zero;
                PublishLocomotionVelocity(Vector3.zero, 0f);
            }

            return 0f;
        }

        /// <summary>The jetpack's float (<see cref="JetpackFlight"/>), at the deck's walk or run speed; the server pays the tank.</summary>
        private void ThrustStep(in BodyMoveReplicate input, bool sideEffects, float deltaTime)
        {
            bool running = RunsWith(input.Has(BodyMoveFlags.Run));
            Vector3 throttle = JetpackFlight.Throttle(input.Intent);
            Vector3 from = transform.position;
            float topSpeed = WorldSpeedPerGaitFor(input.Has(BodyMoveFlags.FacesAim), running) * (running ? RunAnimatorValue : WalkAnimatorValue);
            MoveCoasting(JetpackFlight.Thrust(ref _move, throttle, topSpeed, deltaTime));
            if (_spendsGear && throttle != Vector3.zero && _evaGear != null)
            {
                _evaGear.ServerJetpackFlew(JetpackFlight.Flown(from, transform.position));
            }

            RestStep(input, sideEffects, deltaTime);
            JetpackFlight.Face(ref _move, transform, input.Facing, throttle, _movementFeel, deltaTime);
        }

        /// <summary>
        /// Wind, a blast's shove and a running belt (<see cref="BodyCarriers"/>) move an upright body (one lying ragdolled feels them in its bones, on the owner); in a
        /// rolling seat the shove glides on (<see cref="SeatRules.GlideDecayRate"/>) and the seat rolls along with it.
        /// </summary>
        private void PushStep(in BodyMoveReplicate input, float deltaTime)
        {
            Vector3 push = BodyPushStep.TakePush(ref _move, true, deltaTime, SeatedStep.ShoveDecayRate(gameObject)) + BodyCarriers.MoveOf(transform, IsServerInitialized && IsOwner ? TimeManager.Tick : input.SeenTick, deltaTime);
            if (BodyRagdoll == null || BodyRagdoll.TakesUprightPushes)
            {
                if (!VehicleStep.TryCarry(transform, _characterController, push, false, ref _move, deltaTime)) MoveController(push);
            }
        }

        /// <summary>A float's move; what a wall stopped, the coast loses (<see cref="ZeroGravityRules.CoastAfterBlock"/>).</summary>
        private void MoveCoasting(Vector3 motion) =>
            _move.CoastVelocity = ZeroGravityRules.CoastAfterBlock(_move.CoastVelocity, motion, MoveController(motion));

        /// <summary>One controller move, and how far it got (<see cref="BodyMover.Slide"/>).</summary>
        private Vector3 MoveController(Vector3 motion)
        {
            Vector3 moved = BodyMover.Slide(_characterController, motion);
            _move.Position = transform.position;
            return moved;
        }

        /// <summary>Server: the body may walk now (it isn't held, lying or ragdolled).</summary>
        private bool ServerMayWalk() => (BodyStateMachine == null || BodyStateMachine.Capabilities.CanMove)
            && !(_healthController != null && BodyPresentationIntent.FromSnapshot(_healthController.Snapshot).IsRagdolled())
            && (BodyRagdoll == null || !BodyRagdoll.Presentation.IsRagdolled());

        /// <summary>
        /// Gravity, then the walk: <see cref="BodyMoveStep"/> eases the movement toward the input and turns the body, and the
        /// controller moves it. Facing where it goes (Peaceful, not dragging), the movement turns with the heading, so the body
        /// turns round in an arc; strafing (an aimed gun, a throw's aim, a swing) or pulling a body, it doesn't
        /// (<see cref="MovementInertia"/>). The server's controller is on only for its step, so it never blocks a raycast or
        /// a teleport between steps. Returns how hard the body sprinted (<see cref="SprintExertion.DrainFraction"/>).
        /// </summary>
        private float WalkStep(in BodyMoveReplicate input, bool server, bool sideEffects, float deltaTime)
        {
            using CharacterControllerOwnership.Switched on = CharacterControllerOwnership.On(_characterController);
            if (server || !input.Has(BodyMoveFlags.NoGravity))
            {
                BodyGround.Step(_characterController, transform, deltaTime);
            }

            bool facesAim = input.Has(BodyMoveFlags.FacesAim);
            bool running = RunsWith(input.Has(BodyMoveFlags.Run));
            bool rolls = SeatRegistry.IsRolling(gameObject);
            Vector3 intent = Vector3.ClampMagnitude(new Vector3(input.Intent.x, 0f, input.Intent.z),
                running ? RunAnimatorValue : WalkAnimatorValue);
            BodyMoveInput step = new()
            {
                Intent = intent,
                // A rolling seat goes where the keys point and spins round on its own (SeatSpinYaw), so the way doesn't follow the facing.
                TurnsWithHeading = !facesAim && !input.Has(BodyMoveFlags.FacesSwing) && !IsDragging && !rolls,
                Facing = input.Facing,
                FacingYaw = input.FacingYaw,
                Crawls = _healthController != null && _healthController.Snapshot.State == HealthState.Downed,
            };

            float worldSpeedPerGait = WorldSpeedPerGaitFor(facesAim, running);
            _move.Position = transform.position;
            _move.Rotation = transform.rotation;
            Vector3 walk = BodyMoveStep.Plan(ref _move, step, _movementFeel, _combatRotationLerpMultiplier, worldSpeedPerGait, deltaTime);
            if (rolls)
            {
                _move.Rotation = Quaternion.Euler(0f, SeatedStep.SpinYaw(input, transform.eulerAngles.y, ref _move.SeatSpin, deltaTime), 0f);
            }

            transform.rotation = _move.Rotation;
            Vector3 before = transform.position;
            _characterController.Move(walk + BodySoftContact.PushOn(this, transform.position, 2f * _characterController.radius) * deltaTime);
            BodyMoveStep.Settle(ref _move, walk, transform.position - before, deltaTime);
            _move.Position = transform.position;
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

        /// <summary>The owner's body walks nowhere this step, whatever carries it.</summary>
        private void ShowStanding()
        {
            IntendedMovement = Vector3.zero;
            TargetMovement = Vector3.zero;
            PlaceMovementTarget();
            PublishLocomotionVelocity(Vector3.zero, 0f);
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
        internal bool StandsForContact => isActiveAndEnabled && !StowRegistry.IsStowed(gameObject)
            && (BodyRagdoll == null || BodyRagdoll.Presentation == BodyPresentationState.Locomotion);

        /// <summary>The moving grid under the body took it along between steps.</summary>
        private void CarriedByGrid(GridShift shift)
        {
            BodyGridFrame.Carry(ref _move, shift);
            _steppedPosition = shift.Point(_steppedPosition);
            _rootSmoother.Carry(shift);
        }

        private void RememberStepped() => _steppedPosition = transform.position;

        public override void CreateReconcile()
        {
            BodyMoveReconcile data = BodyMoveReconcile.FromMove(_move);
            data.Position = transform.position;
            data.Rotation = transform.rotation;
            data.Exertion = BodyExertion.Save(_staminaController);
            data.Teleports = _teleports;
            data.Down = BodyRagdoll != null && BodyRagdoll.Presentation.IsRagdolled();
            BodyGridFrame.ToGrid(ref data, _rider);
            ReconcileMove(data);
        }

        /// <summary>
        /// Owner: the server's step at a past tick; FishNet replays the owner's inputs since from here. Not while a ragdoll or
        /// a get-up has the root: the first reconcile after it brings the server's. One with the body down on the server holds
        /// it where it stands, until one finds it up again (<see cref="HeldDownByServer"/>); the collapse eases it over (BodyTimeline).
        /// </summary>
        [Reconcile]
        private void ReconcileMove(BodyMoveReconcile data, Channel channel = Channel.Unreliable)
        {
            // A death destroyed this component, and FishNet still hands it the corpse's reconciles (see StepsHere).
            if (this == null || !IsOwner || IsServerInitialized)
            {
                return;
            }

            bool takes = StepMovesRoot && !data.Down;
            HeldDownByServer = data.Down;
            if (!takes || !BodyGridFrame.ToWorld(ref data, _rider))
            {
                return;
            }

            data.RestoreMove(ref _move);
            BodyExertion.Load(_staminaController, data.Exertion);
            transform.SetPositionAndRotation(data.Position, data.Rotation);
            Physics.SyncTransforms();
            RememberStepped();
            if (data.Teleports != _teleports) // the server placed the body: draw from here, not across
            {
                _teleports = data.Teleports;
                _rootSmoother.Restart(transform);
            }
        }
    }
}
