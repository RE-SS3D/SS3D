using System.Collections.Generic;
using FishNet.Object;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Logging;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Grabbing;
using SS3D.Systems.Entities.Shoving;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Restraints;
using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Lets any body be dragged on a rope, standing, SSD, Downed, Critical or dead (Documents/archive/plans/drag-and-zero-g.plan.md,
    /// M15, Decision 86). A standing player walks out of it by moving (<see cref="RequestBreakFree"/>). The server
    /// runs the drag and checks the end rules. A standing or Downed body's controller steps toward the rope's tether, and
    /// the server moves it: in the step of a body an owner steps (<see cref="TryServerPull"/>, body network state P4.5), so
    /// the owner sees it with the reconcile, and here for a body no one owns. A ragdoll's bones are pulled along by the
    /// server, which simulates every ragdoll (<see cref="Ragdoll.IsRagdollPhysicsAuthority"/>, body network state Phase 5),
    /// toward the tether it works out from where its step has the dragger; every client sees them in the pose.
    /// </summary>
    public sealed class BodyDraggable : NetworkBehaviour, IDragTarget, IDragPlaceable, IInteractionTarget, IGameObjectProvider,
        IOutOfReach
    {
        /// <summary>Under a shut cover no one treats, searches or drags the body (<see cref="IBodyStow.UnderCover"/>).</summary>
        public bool OutOfReach => StowRegistry.IsUnderCover(gameObject);

        /// <summary>The menu entries, built once: outline probes ask on every hover (interactions-framework Pitfalls).</summary>
        private IInteraction[] _dragInteractions;

        /// <summary>Drag and Shove, for a body on no one's rope (<see cref="BodyShove"/>).</summary>
        private IInteraction[] _freeInteractions;

        /// <summary>How quickly the dragged bones' velocity follows the rope, per second.</summary>
        private const float PullResponse = 10f;

        /// <summary>The same behind a held limb: tighter, so floor friction doesn't leave it out of the dragger's reach.</summary>
        private const float HeldPullResponse = 22f;

        /// <summary>The share of the pull the limbs and head get, against the trunk's whole: little, so they trail and flop.</summary>
        private const float LoosePullShare = 0.3f;

        /// <summary>The same while the pull turns the body: more, or their drag on the floor keeps it from coming round.</summary>
        private const float TurningPullShare = 0.6f;

        /// <summary>The pull comes on over this long, seconds, so a body isn't yanked into line as it is grabbed.</summary>
        private const float PullEaseSeconds = 1f;

        /// <summary>The owner asks to break free at most this often while it keeps moving.</summary>
        private const float BreakFreeRequestInterval = 0.2f;

        /// <summary>Angular damping on dragged bones, so the pull slides a ragdoll instead of rolling it.</summary>
        private const float PulledAngularDamping = 8f;

        private DragLimbLift _limbLift;
        private RagdollSmoothing _smoothing;
        private float[] _boneAngularDamping;
        /// <summary>How much of the pull each bone gets: 1 the trunk (hips and spine), <see cref="LoosePullShare"/> the rest.</summary>
        private float[] _pullShare;
        private float _pulledSeconds;
        private bool _spinDamped;
        private Collider[] _boneColliders;

        /// <summary>Who drags the body, set by the server and sent as an event on the body's timeline (<see cref="BodyTimeline"/>).</summary>
        private NetworkObject _draggerObject;

        /// <summary>No dragger: the drag event that ends a drag.</summary>
        internal const int NoDragger = -1;

        /// <summary>A drag's dragger this peer hasn't spawned yet (<see cref="NoDragger"/> for none), and its grip.</summary>
        private int _pendingDragger = NoDragger;
        private GrabGrip _pendingGrip;

        private BodyTimeline _timeline;

        private Ragdoll _ragdoll;
        private BodyRestraint _restraint;
        private HumanHealthController _health;
        private HumanoidBodyStateMachine _bodyState;
        private Transform _hips;
        private Transform _head;
        private Rigidbody[] _bones;

        // Server.
        private Transform _dragger;
        private float _breakOverSeconds;
        private bool _breakFreeRequested;

        /// <summary>
        /// Server: the rope's length, <see cref="DragRules.BodyRestDistance"/> until a placing stretches it, and reeled back in once
        /// the dragger walks off (it stayed stretched until 2026-12-14, and the body trailed up to two tiles behind).
        /// </summary>
        private float _rope = DragRules.BodyRestDistance;

        /// <summary>Server: a placing stretched the rope, and the dragger hasn't walked off since.</summary>
        private bool _holdRope;

        /// <summary>Server: how fast the dragger goes, to tell when they walk off from a placed body.</summary>
        private readonly DraggerPace _pace = new();

        /// <summary>Server: a placing under way (<see cref="ServerPlace"/>), which the body goes to instead of the tether.</summary>
        private readonly DragPlacing _placing = new();

        /// <summary>Server: the body was thrown or slammed on a table, and is still on its way.</summary>
        private IBodyFlight _flight;

        // Owner.
        private float _lastBreakFreeRequestAt = float.NegativeInfinity;

        private GrabGrip _grip;
        private BodyGrab _grab;

        /// <summary>On every peer: the dragger or their grip changed (the held player's alert and resist key listen).</summary>
        public event System.Action GripChanged;

        public bool Dragged => _draggerObject != null;

        public HandSide DraggerHand => _grip.Hand;

        /// <summary>The dragger's grip, meaningless while <see cref="Dragged"/> is false.</summary>
        public GrabGrip Grip => _grip;

        /// <summary>The hold on this body (main-hud.md §7).</summary>
        public BodyGrab Grab => _grab ??= new BodyGrab(this);

        public NetworkObject DraggerObject => _draggerObject;

        public GameObject GetGameObject() => gameObject;

        /// <summary>Interaction targets resolve their object through this (interactions-framework Pitfalls); null once despawned.</summary>
        public GameObject GameObject => this != null ? gameObject : null;

        /// <summary>Any body can be dragged (Decision 86); false only before the body is set up.</summary>
        public bool IsDraggableNow => Cache();

        /// <summary>Where the body is: its hips while ragdolled (the root lags there), else its root.</summary>
        public Vector3 BodyPosition => Cache() && _ragdoll.IsKnockedDown && _hips != null ? _hips.position : transform.position;

        /// <summary>
        /// Server: as <see cref="BodyPosition"/>, but where its last step left a standing body. The server draws another player's
        /// body where it was a moment before (<c>BodyTimeline</c>), so a rule about where someone is now asks this.
        /// </summary>
        internal Vector3 ServerBodyPosition =>
            Cache() && _ragdoll.IsKnockedDown && _hips != null ? _hips.position : ClimbSpace.RootOf(gameObject);

        public Vector3 FootprintPosition
        {
            get
            {
                Vector3 body = BodyPosition;
                return new Vector3(body.x, transform.position.y, body.z);
            }
        }

        /// <summary>The hips, for the start cone (Decision 26).</summary>
        public Transform Hips => Cache() && _hips != null ? _hips : transform;

        public bool IsInStartCone(Transform dragger) =>
            dragger != null && DragRules.IsInDragCone(dragger.position, dragger.forward, BodyPosition);

        /// <summary>
        /// Offers Drag (and Shove) on a body nobody drags and Drop on your own drag; someone else's drag offers
        /// nothing at all (Decision 26).
        /// </summary>
        private IInteraction[] CreateDragInteractions(InteractionEvent interactionEvent)
        {
            Entity source = interactionEvent.Source?.GetActorComponent<Entity>();
            bool draggedBySource = Dragged && source != null && _draggerObject == source.NetworkObject;
            if (DragRules.Offer(Dragged, draggedBySource, IsDraggableNow) == DragOffer.None)
            {
                return System.Array.Empty<IInteraction>();
            }

            // On the menu and Ctrl + click, never a plain click's default (owner, 2026-12-14), to start or to let go.
            _dragInteractions ??= new IInteraction[] { new MenuOnlyDragInteraction(this) };
            return Dragged
                ? _dragInteractions
                : _freeInteractions ??= new IInteraction[] { _dragInteractions[0], new ShoveInteraction(new BodyShove(this)) };
        }

        /// <summary>The body's only interaction target: its drag's verbs, its hold's, its handcuffs' whoever drags it, and rolling out its own fire.</summary>
        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            IInteraction[] drag = FireRollInteraction.AddTo(Grab.AddInteractions(CreateDragInteractions(interactionEvent), interactionEvent), this);
            return _restraint != null || TryGetComponent(out _restraint) ? _restraint.AddInteractions(drag) : drag;
        }

        public override void OnStartNetwork()
        {
            base.OnStartNetwork();
            // Listed so an airlock sees a body lying in its doorway, dragged or not (AirlockDoorway).
            SceneRegistry<BodyDraggable>.Register(this);
            Cache();
            TimeManager.OnPreTick += DrawBones;
            TimeManager.OnUpdate += DrawBones;
            GridRider rider = GridRider.Of(gameObject);
            rider.Carrying += BeforeCarry;
            rider.Carried += AfterCarry;
        }

        public override void OnStopNetwork()
        {
            TimeManager.OnPreTick -= DrawBones;
            TimeManager.OnUpdate -= DrawBones;
            if (TryGetComponent(out GridRider rider))
            {
                rider.Carrying -= BeforeCarry;
                rider.Carried -= AfterCarry;
            }

            SetSlidingAlongWalls(false);
            SceneRegistry<BodyDraggable>.Unregister(this);
            DragRegistry.Forget(this);
            base.OnStopNetwork();
        }

        public override void OnStopServer()
        {
            if (Dragged)
            {
                ServerEnd(DragEndReason.Despawned);
            }

            base.OnStopServer();
        }

        /// <summary>
        /// A drag event reaches this peer (<see cref="BodyTimeline"/>): at once on the server and for the body's owner, at its
        /// tick for everyone else, and with the body's spawn for a late joiner. <see cref="NoDragger"/> ends the drag. A late
        /// joiner can spawn the body before its dragger: the drag shows once the dragger has spawned here too.
        /// </summary>
        internal void ApplyDragEvent(int draggerId, GrabGrip grip)
        {
            NetworkObject dragger = DraggerObjectFor(draggerId);
            _pendingDragger = dragger == null ? draggerId : NoDragger;
            _pendingGrip = grip;
            ApplyDragger(dragger, grip);
        }

        private NetworkObject DraggerObjectFor(int id)
        {
            if (id == NoDragger)
            {
                return null;
            }

            return (IsServerInitialized ? NetworkManager.ServerManager.Objects.Spawned : NetworkManager.ClientManager.Objects.Spawned)
                .TryGetValue(id, out NetworkObject spawned) ? spawned : null;
        }

        private void ApplyDragger(NetworkObject dragger, GrabGrip grip)
        {
            NetworkObject previous = _draggerObject;
            _draggerObject = dragger;
            _grip = grip;
            if (previous != dragger)
            {
                DragRegistry.OnDraggerChanged(this, previous, dragger);
            }

            if (IsServerInitialized)
            {
                Grab.ServerApplyStage();
            }

            GripChanged?.Invoke();
        }

        public bool CanBeDraggedBy(Transform dragger)
        {
            if (dragger == null || dragger == transform || !IsDraggableNow)
            {
                return false;
            }

            if (dragger.TryGetComponent(out Ragdoll draggerBody) && draggerBody.Presentation != BodyPresentationState.Locomotion)
            {
                return false;
            }

            // One drag per body (plan Decision 50).
            if (dragger.TryGetComponent(out NetworkObject draggerObject)
                && DragRegistry.TryGetTarget(draggerObject, out object held) && !ReferenceEquals(held, this))
            {
                return false;
            }

            Transform current = Dragged ? _draggerObject.transform : null;
            return Draggable.MayChangeDrag(true, dragger, current, BodyPosition);
        }

        public void ServerSetDrag(bool drag, Transform dragger, HandSide hand = HandSide.Right)
        {
            if (this.RefuseOnClient()) return;
            if (!drag)
            {
                if (Dragged && (dragger == null || dragger == _dragger))
                {
                    ServerEnd(DragEndReason.Released);
                }

                return;
            }

            if (Dragged || !CanBeDraggedBy(dragger))
            {
                return;
            }

            // A seat that can't come along (a booth) lets go of them: they're dragged out of it (owner, 2026-12-15).
            if (_bodyState != null && SeatRegistry.TryGetSeatOf(gameObject, out ISeat seat) && !seat.ComesAlong)
            {
                _bodyState.ServerGetOutOfSeat();
            }

            _dragger = dragger;
            ServerSendDrag(dragger.GetComponent<NetworkObject>(), new GrabGrip(hand));
            _breakOverSeconds = 0f;
            _breakFreeRequested = false;
            _rope = DragRules.BodyRestDistance;
            _holdRope = false;
            _pace.Reset();
            _placing.Stop();
            _bodyState?.SetBeingDragged(true);
        }

        /// <summary>
        /// Server: slides the body along a route onto a tile's middle (<see cref="DragPlaceInteraction"/>): its controller steps
        /// there, or a ragdoll's trunk is pulled there with its held limb let go, and the rope then holds it at that length.
        /// </summary>
        public void ServerPlace(IReadOnlyList<Vector3> route)
        {
            // Someone held stays in the holder's arms.
            if (!IsServerInitialized || !Dragged || _dragger == null || route.Count == 0 || Grab.Stage != GrabStage.Drag)
            {
                return;
            }

            _rope = DragPlaceRules.RopeAfter(_rope, _dragger.position, route[route.Count - 1]);
            _holdRope = true;
            _placing.Begin(BodyPosition, route, transform.position.y);
            _breakOverSeconds = 0f;
            _limbLift?.Release();
        }

        /// <summary>Server: the same dragger grips tighter or looser, or the held one starts or stops struggling (<see cref="BodyGrab"/>).</summary>
        internal void ServerSetGrip(GrabGrip grip)
        {
            if (this.RefuseOnClient()) return;
            if (!Dragged)
            {
                return;
            }

            _placing.Stop();
            _holdRope = false;
            ServerSendDrag(_draggerObject, grip);
        }

        /// <summary>Server: the held one worked their way out.</summary>
        internal void ServerBreakFree()
        {
            if (this.RefuseOnClient()) return;
            if (Dragged)
            {
                ServerEnd(DragEndReason.BrokeFree);
            }
        }

        private void ServerSendDrag(NetworkObject dragger, GrabGrip grip)
        {
            if (this.RefuseOnClient()) return;
            if (_timeline == null)
            {
                _timeline = GetComponent<BodyTimeline>();
            }

            _timeline.ServerDrag(dragger, grip);
        }

        private void ServerEnd(DragEndReason reason)
        {
            if (this.RefuseOnClient()) return;
            Log.Information(this, "Drag of {body} ended: {reason}", Logs.ServerOnly, name, reason);
            _dragger = null;
            _placing.Stop();
            ServerSendDrag(null, new GrabGrip(_grip.Hand));
            if (_bodyState != null)
            {
                _bodyState.SetBeingDragged(false);
            }
        }

        private void Update()
        {
            if (_pendingDragger != NoDragger && DraggerObjectFor(_pendingDragger) is NetworkObject pending)
            {
                _pendingDragger = NoDragger;
                ApplyDragger(pending, _pendingGrip);
            }

            if (IsServerInitialized && Dragged)
            {
                ServerTick(Time.deltaTime);
            }

            if (!IsPulledHere())
            {
                return;
            }

            if (_ragdoll.IsKnockedDown)
            {
                // A body at rest goes back under physics to be pulled (a dragged one never comes to rest).
                _ragdoll.ServerWakeRagdoll();
                _limbLift.Watch(_draggerObject.transform, Time.deltaTime);
            }
        }

        private void FixedUpdate()
        {
            // First: everything below reads the bones where the simulation has them, not where the last frame drew them.
            if (IsMover() && _ragdoll.IsRagdollPhase)
            {
                _smoothing.BeforeStep();
            }
            else
            {
                _smoothing?.Stop();
            }

            if (_flight != null && !_flight.ServerTick())
            {
                _flight = null;
            }

            bool pulling = IsPulledHere() && _ragdoll.IsKnockedDown;
            if (pulling && _hips != null)
            {
                _pulledSeconds += Time.fixedDeltaTime;
                float ease = Mathf.SmoothStep(0f, 1f, _pulledSeconds / PullEaseSeconds);
                // Held, the body goes where its wrist or ankle is taken. With nothing to hold, its hips take the tether.
                // Placed, the trunk slides onto the tile at once, and the held limb is taken up again once it is there.
                if (_placing.Active)
                {
                    if (DragRules.TryGetRagdollPullVelocity(_hips.position, _placing.Waypoint, DragRules.CatchUpSpeed,
                        out Vector3 placed))
                    {
                        PullBones(placed, PullResponse, 0f);
                    }
                }
                else if (_limbLift.Pull(_draggerObject.transform, BodyPosition, _grip, _rope,
                    Time.fixedDeltaTime, ease, out Vector3 follow, out float turn))
                {
                    if (follow.sqrMagnitude > 0.0025f || turn != 0f)
                    {
                        PullBones(follow, HeldPullResponse * ease, turn);
                    }
                }
                else if (DragRules.TryGetRagdollPullVelocity(_hips.position, Tether(), DragRules.CatchUpSpeed, out Vector3 velocity))
                {
                    PullBones(velocity, PullResponse * ease, 0f);
                }
            }
            else
            {
                _pulledSeconds = 0f;
                _limbLift?.Release();
            }

            if (pulling != _spinDamped)
            {
                SetSpinDamping(pulling);
                SetSlidingAlongWalls(pulling);
            }
        }

        /// <summary>
        /// Draws the bones for this frame ahead of everything that reads them: before each network tick, so the poses sent are
        /// evenly spaced however the physics steps fell between ticks, and before the frame's updates, so <see cref="Ragdoll"/>
        /// moves the root after the same pose that is rendered.
        /// </summary>
        private void DrawBones() => _smoothing?.Draw();

        private void BeforeCarry() => _smoothing?.BeforeCarry();

        private void AfterCarry(GridShift shift) => _smoothing?.AfterCarry(shift);

        /// <summary>
        /// Floor friction turns the pull into spin, and an undamped ragdoll rolled over and over behind the dragger
        /// (owner hand test, 2026-11-20). The trunk resists spinning only while the rope pulls it; the limbs stay loose.
        /// </summary>
        private void SetSpinDamping(bool on)
        {
            _spinDamped = on;
            if (_bones == null)
            {
                return;
            }

            for (int i = 0; i < _bones.Length; i++)
            {
                if (_bones[i] != null)
                {
                    _bones[i].angularDamping = on && _pullShare[i] >= 1f ? PulledAngularDamping : _boneAngularDamping[i];
                }
            }
        }

        /// <summary>
        /// The rope pulls straight at the dragger, so a body beside the line through a doorway is pulled into the wall next to
        /// it, and friction held it there until the drag snagged. While pulled, its bones slide along walls and door frames.
        /// </summary>
        private void SetSlidingAlongWalls(bool on)
        {
            if (_boneColliders == null)
            {
                return;
            }

            foreach (Collider bone in _boneColliders)
            {
                if (on)
                {
                    DragContacts.SlideAlong(bone);
                }
                else
                {
                    DragContacts.Release(bone);
                }
            }
        }

        private bool IsMover() => Cache() && _ragdoll.IsRagdollPhysicsAuthority();

        /// <summary>Someone drags the body and this peer simulates it, so this peer moves it.</summary>
        private bool IsPulledHere() => _draggerObject != null && IsMover();

        /// <summary>
        /// Where the rope puts the body now. Worked out by the peer that moves it, every time, and never sent: a point that
        /// arrives a few times a second moves the body in bursts. On the tick (<see cref="TryServerPull"/>) the dragger's root
        /// is its stepped one. In <c>FixedUpdate</c> the ragdoll pull reads the drawn root on purpose, not
        /// <c>ServerRoot</c>: the hand it holds by is drawn too, and a tether ahead of that hand would pull the two apart.
        /// </summary>
        private Vector3 Tether() =>
            DragRules.TetherPoint(_draggerObject.transform.position, BodyPosition, _rope);

        /// <summary>Standing, or Downed and done falling: the rope moves the body's controller, not its bones.</summary>
        private bool IsOnController() =>
            _ragdoll.IsDowned ? !_ragdoll.IsFallingDowned : _ragdoll.Presentation == BodyPresentationState.Locomotion;

        /// <summary>
        /// Someone drags the body while it gets up. Its walk is off until it stands, but the rope moves it as it does a standing
        /// one: the server's step pulls it, and its owner sees that with the reconcile.
        /// </summary>
        internal static bool IsPulledUp(Ragdoll ragdoll) =>
            ragdoll != null && ragdoll.IsGettingUp && ragdoll.Presentation == BodyPresentationState.Locomotion
            && ragdoll.TryGetComponent(out BodyDraggable draggable) && draggable.Dragged;

        /// <summary>
        /// Owner: what a drag does to its keys this tick. A dragged Downed, cuffed or held body holds still, as the rope moves it (Decision 14):
        /// true. A standing player who moves walks out of the drag (Decision 86); the server ends it.
        /// </summary>
        internal static bool OwnerHoldsStill(HumanoidBodyStateMachine state, Ragdoll ragdoll, Vector2 keys)
        {
            if (state == null || !state.Snapshot.IsBeingDragged)
            {
                return false;
            }

            if (HoldsStill(state, ragdoll))
            {
                return true;
            }

            if (keys.sqrMagnitude > 0.0001f && state.TryGetComponent(out BodyDraggable draggable))
            {
                draggable.RequestBreakFree();
            }

            return false;
        }

        /// <summary>
        /// Owner: its player is moving while dragged, so ask the server to end the drag. The server decides with
        /// <see cref="DragRules.MayBreakFree"/>, so only a standing body walks out of it (Decision 86).
        /// </summary>
        public void RequestBreakFree()
        {
            if (!Dragged || !IsOwner || Time.time - _lastBreakFreeRequestAt < BreakFreeRequestInterval)
            {
                return;
            }

            _lastBreakFreeRequestAt = Time.time;
            CmdBreakFree();
        }

        /// <summary>A dragged body that can't walk against the rope: Downed, held, or cuffed (/tg/ "You're restrained! You can't move!").</summary>
        public static bool HoldsStill(Component body, Ragdoll ragdoll) => (ragdoll != null && ragdoll.IsDowned) || BodyGrab.HandsBound(body);

        /// <summary>Owner of a holder: throws whoever this body holds (<see cref="BodyThrow"/>).</summary>
        [AuthorityCheck(AuthorityKind.Revalidated, "BodyThrow.MayThrow; GrabRules.ThrowAt clamps the aim")]
        [ServerRpc]
        internal void CmdThrowHeld(GridPoint aim)
        {
            if (RpcInput.IsFinite(aim))
            {
                BodyThrow.ServerAsked(this, aim);
            }
        }

        internal void ServerFly(IBodyFlight flight)
        {
            if (this.RefuseOnClient()) return;
            _flight?.ServerEnd();
            _flight = flight;
            flight.ServerBegin();
        }

        [ServerRpc]
        private void CmdBreakFree() => ServerRequestBreakFree();

        /// <summary>Server: the body's player moved; the next drag tick ends the drag if the body may break free.</summary>
        public void ServerRequestBreakFree()
        {
            if (this.RefuseOnClient()) return;
            if (Dragged)
            {
                _breakFreeRequested = true;
            }
        }

        private void ServerTick(float seconds)
        {
            Vector3 body = BodyPosition;
            bool draggerGone = _dragger == null || _draggerObject == null || !_draggerObject.IsSpawned;
            Vector3 dragger = draggerGone ? body : _dragger.position;
            Vector3 apart = dragger - body;
            apart.y = 0f;

            DragEndInputs inputs = new()
            {
                DraggerGone = draggerGone,
                DraggerCanAct = draggerGone || DragRules.CanDraggerAct(_dragger),
                Snagged = DragRules.TickBreak(ref _breakOverSeconds, apart.magnitude, seconds),
                TargetBrokeFree = _breakFreeRequested && !BodyGrab.HandsBound(this) && DragRules.MayBreakFree(_ragdoll.Presentation,
                    _health != null ? BodyPresentationIntent.FromSnapshot(_health.Snapshot) : _ragdoll.Presentation, _ragdoll.IsGettingUp, true),
                DraggerFloating = !draggerGone && IsFloating(_dragger, dragger),
                TargetFloating = HumanoidSpaceSupport.IsUnsupportedAt(body),
            };

            _breakFreeRequested = false;
            DragEndReason reason = DragRules.EvaluateEnd(inputs);
            if (reason != DragEndReason.None)
            {
                ServerEnd(reason);
                return;
            }

            Grab.ServerWatch();

            // A ragdoll is pulled no closer than a few centimetres, so that counts as there.
            _placing.Tick(body, seconds, DragPlaceRules.NothingToDoDistance);

            // A placed body stays where it was put until the dragger walks off; then the rope reels it in close again.
            _pace.Watch(dragger, seconds);
            _holdRope &= _placing.Active || !_pace.WalkingOff;
            if (!_holdRope)
            {
                _rope = DragRules.ReelIn(_rope, DragRules.BodyRestDistance, seconds);
            }
        }

        private static bool IsFloating(Transform dragger, Vector3 position) =>
            (dragger.TryGetComponent(out HumanoidBodyStateMachine state) && state.Snapshot.IsFloating)
            || HumanoidSpaceSupport.IsUnsupportedAt(position);

        /// <summary>
        /// Server, from the body's step, owned (P4.5) or not (<see cref="UnownedStep"/>): the rope's move on its controller this tick, turning it after
        /// the dragger. The step runs on the tick, with every stepped body back at its stepped root, so the tether reads where
        /// the dragger's step left it, not where a frame drew it.
        /// </summary>
        internal bool TryServerPull(float seconds, out Vector3 step)
        {
            step = default;
            if (!IsServerInitialized || _draggerObject == null || !Cache() || _ragdoll.IsKnockedDown || !IsOnController())
            {
                return false;
            }

            step = PullStep(seconds);
            return true;
        }

        /// <summary>Held on its feet: before the holder, a little to one side, facing as they do. A held body on the floor still trails.</summary>
        internal bool IsHeldUpright => Grab.Stage != GrabStage.Drag && Cache() && !_ragdoll.IsDowned && !_ragdoll.IsKnockedDown;

        /// <summary>
        /// The planar move toward the tether (onto the tile it is placed on, or before the holder), with the turn after the
        /// dragger, held to the deck.
        /// </summary>
        private Vector3 PullStep(float seconds)
        {
            Transform dragger = _draggerObject.transform;
            bool held = IsHeldUpright;
            Vector3 move = _placing.Active
                ? _placing.Step(transform.position, seconds)
                : DragRules.MoverStep(transform.position,
                    held ? GrabRules.HoldPoint(dragger.position, dragger.forward, transform.position, Grip.Hand, seconds) : Tether(),
                    DragRules.CatchUpSpeed, seconds);
            if (held)
            {
                transform.rotation = Quaternion.AngleAxis(GrabRules.HoldTurn(transform.forward, dragger.forward, seconds), Vector3.up) * transform.rotation;
            }

            Vector3 step = move + (held ? Vector3.zero : TurnAfterPull(seconds));
            step.y = -2f * seconds; // stay on the deck
            return step;
        }

        /// <summary>
        /// Turns a body on its controller after the dragger once they come round further than it lets them
        /// (<see cref="DragRules.PullTurnSpeed"/>), and returns the planar move that keeps a lying one turning about its hips.
        /// A player's own aim, in a combat stance, still says where their standing body faces.
        /// </summary>
        private Vector3 TurnAfterPull(float seconds)
        {
            bool lying = _ragdoll.IsDowned;
            bool aiming = !lying && Owner.IsValid && _bodyState != null
                && _bodyState.Snapshot.CombatMode != HumanoidCombatMode.Peaceful;
            if (_hips == null || _head == null || aiming)
            {
                return Vector3.zero;
            }

            Vector3 pivot = lying ? _hips.position : transform.position;
            Vector3 toDragger = _draggerObject.transform.position - pivot;
            // A lying body is pulled by an arm, so its head comes round to lead.
            Vector3 lead = lying ? _head.position - _hips.position : transform.forward;
            float free = lying ? DragRules.DownedPullAngle : DragRules.PullTurnAngle;
            float degrees = DragRules.PullTurnSpeed(lead, toDragger, free, DragRules.PullTurnRate) * seconds;
            if (degrees == 0f)
            {
                return Vector3.zero;
            }

            Quaternion turn = Quaternion.AngleAxis(degrees, Vector3.up);
            Vector3 offset = transform.position - pivot;
            transform.rotation = turn * transform.rotation;
            Vector3 shift = (turn * offset) - offset;
            shift.y = 0f;
            return shift;
        }

        /// <summary>
        /// A ragdoll slides after its trunk: the hips' and spine's planar velocity follows <paramref name="velocity"/>, and
        /// every other free bone gets a share of that (<see cref="LoosePullShare"/>), so the joints don't stretch or spin the
        /// corpse the way a pull on one bone alone would (plan Risk 2) while its limbs still trail. A
        /// <paramref name="turn"/>, degrees per second, swings it round its hips, the limbs taking more of it
        /// (<see cref="TurningPullShare"/>).
        /// </summary>
        private void PullBones(Vector3 velocity, float response, float turn)
        {
            if (_bones == null)
            {
                return;
            }

            Vector3 spin = Vector3.up * (turn * Mathf.Deg2Rad);

            for (int i = 0; i < _bones.Length; i++)
            {
                Rigidbody bone = _bones[i];
                if (bone == null || bone.isKinematic)
                {
                    continue;
                }

                Vector3 planar = bone.linearVelocity;
                planar.y = 0f;
                Vector3 wanted = velocity + Vector3.Cross(spin, bone.position - _hips.position);
                wanted.y = 0f;
                float share = turn != 0f ? Mathf.Max(_pullShare[i], TurningPullShare) : _pullShare[i];
                bone.AddForce((wanted - planar) * (response * share), ForceMode.Acceleration);
                if (turn != 0f)
                {
                    bone.AddTorque(Vector3.up * ((spin.y - bone.angularVelocity.y) * (response * share)), ForceMode.Acceleration);
                }
            }
        }

        private bool Cache()
        {
            if (_ragdoll != null)
            {
                return true;
            }

            _ragdoll = GetComponent<Ragdoll>();
            _health = GetComponent<HumanHealthController>();
            _bodyState = GetComponent<HumanoidBodyStateMachine>();
            Animator animator = GetComponent<Animator>();
            _hips = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
            _head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            _limbLift = new DragLimbLift(animator);
            RagdollPart[] parts = GetComponentsInChildren<RagdollPart>(true);
            _bones = new Rigidbody[parts.Length];
            _boneColliders = new Collider[parts.Length];
            _boneAngularDamping = new float[parts.Length];
            _pullShare = new float[parts.Length];
            Transform spine = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Spine) : null;
            for (int i = 0; i < parts.Length; i++)
            {
                _bones[i] = parts[i].GetComponent<Rigidbody>();
                _boneColliders[i] = parts[i].GetComponent<Collider>();
                _boneAngularDamping[i] = _bones[i] != null ? _bones[i].angularDamping : 0f;
                _pullShare[i] = parts[i].transform == _hips || parts[i].transform == spine ? 1f : LoosePullShare;
            }

            _smoothing = new RagdollSmoothing(_bones);

            return _ragdoll != null;
        }
    }
}
