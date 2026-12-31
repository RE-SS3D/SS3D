using FishNet.Component.Transforming;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Shoving;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// A place to sit (catalog U23, /tg/ <c>/obj/structure/chair</c>): offers Sit to a standing body in reach and Stand up to
    /// its sitter, and replicates who sits and how far they are into sitting down or getting up (<see cref="SeatPhase"/>), so
    /// every peer's procedural body poses the same (<c>SeatLayer</c>). The server runs the sitting itself
    /// (<see cref="BodySeating"/>) through <see cref="ISeat"/>, and finds the seat in <see cref="SeatRegistry"/>. A seat with
    /// several places (a booth) has one anchor per place, each on its own object.
    /// </summary>
    public sealed class SeatAnchor : NetworkActor, IInteractionTarget, IGameObjectProvider, ISeat
    {
        [Tooltip("The seat's spot: on the seat's surface under where the hips go, facing the way the sitter faces. This object when unset.")]
        [SerializeField] private Transform _sitTransform;

        [Tooltip("Nudges the hips from the seat's spot, in the spot's frame (x right, y up, z forward), metres.")]
        [SerializeField] private Vector3 _hipsOffset = new(0f, 0.08f, 0f);

        [Tooltip("The whole-body pose the sitter takes, by its id in the seat pose library (the viewer's Objects tab authors it). "
            + "Seats that sit alike share one.")]
        [SerializeField] private string _poseId = "Chair";

        [Tooltip("The object that follows the sitter round, and along when it rolls (the chair's root). The seat's network object when unset.")]
        [SerializeField] private Transform _turns;

        [Tooltip("The seat rolls (an office chair): the sitter's move keys move it, the chair following the body, instead of spinning in place.")]
        [SerializeField] private bool _rolls;

        /// <summary>Its sitter took it up on a belt (<see cref="IDeckStep"/>), and it isn't back down off it yet.</summary>
        private bool _raised;

        [Tooltip("The part that swivels on the base (an office chair's seat), with the sit point on it: it turns with the sitter at once, "
            + "the base after it at Base Turn Rate. The whole seat turns as one when unset.")]
        [SerializeField] private Transform _swivel;

        [Tooltip("With a swivel, how fast the base turns after the sitter, degrees a second: the seat turns further than the wheels.")]
        [SerializeField] private float _baseTurnRate = 90f;

        [Tooltip("The seat turns under its sitter (a chair). Off, it holds still and so does the sitter (a booth, a bench).")]
        [SerializeField] private bool _spins = true;

        [Tooltip("Shown only while someone sits here: a shuttle seat's belt across them. None on most seats.")]
        [SerializeField] private GameObject _belt;

        /// <summary>FishNet takes a rate of exactly 0 for "none given" and uses 0.1 s.</summary>
        private const float EveryTick = 0.001f;

        private readonly SyncVar<NetworkObject> _occupant = new(new SyncTypeSettings(EveryTick));
        private readonly SyncVar<SeatPhase> _phase = new(new SyncTypeSettings(EveryTick));

        /// <summary>
        /// Where the sitter left the seat (position and yaw of <see cref="Turns"/> on the map it hangs under), once a sitter has moved it: a seat
        /// without a network transform of its own (a plastic chair) is put there on every client, late joiners too.
        /// </summary>
        private readonly SyncVar<Vector3> _restPosition = new();
        private readonly SyncVar<float> _restYaw = new();
        private readonly SyncVar<bool> _hasRest = new();
        /// <summary>The swivel's turn on the base where the sitter left it, degrees (the base's own place may be its network transform's).</summary>
        private readonly SyncVar<float> _restSwivelYaw = new();

        /// <summary>An empty rolling seat's spin from a shove, degrees a second: the base's on the server (its network transform sends it), the swivel's on every peer.</summary>
        private float _baseSpin;
        private float _swivelSpin;

        private SeatBump _bump;
        private SleepingLateUpdate _moving;

        /// <summary>Server: this seat running into others (<see cref="SeatBump"/>).</summary>
        internal SeatBump Bump => _bump ??= new SeatBump(this);

        private GameObject _sitter;
        private float _phaseStartedAt;
        private StandUpInteraction _standUp;
        private SitInteraction _sit;

        public Transform SitTransform => _sitTransform != null ? _sitTransform : transform;

        public Vector3 RootPosition => SitTransform.position;

        /// <summary>The object that turns with the sitter.</summary>
        public Transform Turns => _turns != null ? _turns : NetworkObject != null ? NetworkObject.transform : transform;

        /// <summary>The seat is there to sit on: not destroyed, despawned or hidden, nor wrecked and waiting to be cleared away.</summary>
        public bool Exists => this != null && isActiveAndEnabled
            && !(TryGetComponent(out PlacedTileObject placed) && placed.IntegrityStage == StructuralIntegrityStage.Destroyed);

        public SeatPhase Phase => _phase.Value;

        public string PoseId => _poseId;

        public bool Rolls => _rolls;

        public bool Spins => _spins;

        public bool ComesAlong => Turns.TryGetComponent(out IDragTarget _);

        /// <summary>Server: a bump can move this seat (an empty one free to slide, or a rolling one with its sitter); otherwise it is a wall.</summary>
        internal bool Movable => _phase.Value == SeatPhase.Seated
            ? _rolls && _sitter != null
            : _phase.Value == SeatPhase.Empty && TryGetComponent(out Draggable draggable) && !draggable.Dragged && !draggable.IsLocked;

        /// <summary>The body that sits here, or is getting in or out; null when empty.</summary>
        public GameObject Sitter => _sitter;

        /// <summary>Seconds since this peer saw the phase change.</summary>
        public float PhaseElapsed => Time.time - _phaseStartedAt;

        /// <summary>Where the hips go, in the world.</summary>
        public Vector3 HipsPosition => SitTransform.TransformPoint(_hipsOffset);

        /// <summary>The way the sitter faces: the spot's forward along the floor.</summary>
        public Quaternion Facing
        {
            get
            {
                Vector3 forward = SitTransform.forward;
                forward.y = 0f;
                return forward.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(forward, Vector3.up) : Quaternion.identity;
            }
        }

        public Vector3[] ExitSpots(Vector3 spot) => SeatRules.ExitSpots(spot, SitTransform.forward, SitTransform.right);

        /// <summary>A chair has nothing to hold on to.</summary>
        public bool TryGetHandles(out Vector3 pivot, out Quaternion turned)
        {
            pivot = default;
            turned = Quaternion.identity;
            return false;
        }

        /// <summary>A chair turns toward the aim, so nothing limits it.</summary>
        public bool TryGetAimArc(out AimArc arc)
        {
            arc = default;
            return false;
        }

        private void Reset()
        {
            _sitTransform = transform;
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _occupant.OnChange += HandleOccupantChanged;
            _phase.OnChange += HandlePhaseChanged;
            _restPosition.OnChange += HandleRestChanged;
            _restYaw.OnChange += HandleRestChanged;
            _hasRest.OnChange += HandleRestChanged;
            _restSwivelYaw.OnChange += HandleRestChanged;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            ApplyRest();
        }

        protected override void OnStart()
        {
            base.OnStart();
            _moving = SleepingLateUpdate.On(gameObject, Move);
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            if (TryGetComponent(out Draggable draggable))
            {
                draggable.ServerMoved += Wake;
            }
        }

        public override void OnStopServer()
        {
            if (TryGetComponent(out Draggable draggable))
            {
                draggable.ServerMoved -= Wake;
            }

            base.OnStopServer();
        }

        /// <summary>Somebody takes the seat or it starts to move: <see cref="Move"/> runs until it stands empty and still. Before its start it is awake already.</summary>
        private void Wake()
        {
            if (_moving != null)
            {
                _moving.Wake();
            }
        }

        public override void OnStopNetwork()
        {
            base.OnStopNetwork();
            SetSitter(null, false);
        }

        protected override void OnDestroyed()
        {
            base.OnDestroyed();
            SetSitter(null, false);
        }

        /// <summary>Sit, for a standing body in reach of a free seat; Stand up, for its sitter.</summary>
        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            _sit ??= new SitInteraction(this);
            _standUp ??= new StandUpInteraction(this);
            return new IInteraction[] { _sit, _standUp };
        }

        /// <summary>Server: <paramref name="body"/> starts sitting down here.</summary>
        public void ServerOccupy(NetworkObject body)
        {
            // Still sliding, from a shove or off a belt, it would leave its sitter behind while they sit down.
            if (TryGetComponent(out Draggable draggable))
            {
                draggable.ServerStopSlide();
            }

            _occupant.Value = body;
            _phase.Value = SeatPhase.SittingDown;
        }

        public void ServerSetPhase(SeatPhase phase)
        {
            if (_phase.Value == SeatPhase.Seated && phase != SeatPhase.Seated)
            {
                ServerKeepRest();
            }

            _phase.Value = phase;
        }

        /// <summary>Server: the sitter has gone.</summary>
        public void ServerRelease()
        {
            if (_phase.Value == SeatPhase.Seated)
            {
                ServerKeepRest();
            }

            _phase.Value = SeatPhase.Empty;
            _occupant.Value = null;
        }

        /// <summary>
        /// Server: the seat stops following its sitter here (<see cref="Move"/>), so this is where it stays. A seat whose
        /// network transform sends its place takes only the swivel's turn from here.
        /// </summary>
        private void ServerKeepRest()
        {
            Transform turns = Turns;
            MapFrame frame = TileMaps.FrameHolding(turns);
            _restPosition.Value = frame.ToMap(turns.position);
            _restYaw.Value = frame.HeadingToMap(turns.eulerAngles.y);
            _restSwivelYaw.Value = _swivel != null ? _swivel.localEulerAngles.y : 0f;
            _hasRest.Value = true;
        }

        private void HandleRestChanged<T>(T previous, T next, bool asServer)
        {
            if (!asServer)
            {
                ApplyRest();
            }
        }

        /// <summary>A client (not the server, whose seat is the source): the seat goes where its last sitter left it, unless someone sits in it now.</summary>
        private void ApplyRest()
        {
            if (IsServerInitialized || !_hasRest.Value || _phase.Value == SeatPhase.Seated)
            {
                return;
            }

            Transform turns = Turns;
            if (!turns.TryGetComponent(out NetworkTransform _))
            {
                Vector3 euler = turns.eulerAngles;
                MapFrame frame = TileMaps.FrameHolding(turns);
                turns.SetPositionAndRotation(frame.ToWorld(_restPosition.Value), Quaternion.Euler(euler.x, frame.Heading + _restYaw.Value, euler.z));
            }

            if (_swivel != null)
            {
                Vector3 local = _swivel.localEulerAngles;
                _swivel.localRotation = Quaternion.Euler(local.x, _restSwivelYaw.Value, local.z);
            }
        }



        private void HandleOccupantChanged(NetworkObject previous, NetworkObject next, bool asServer)
        {
            // A host gets every change twice (as server and as client): the second finds it already set.
            SetSitter(next != null ? next.gameObject : null);
            Wake();
        }

        private void HandlePhaseChanged(SeatPhase previous, SeatPhase next, bool asServer)
        {
            if (previous != next)
            {
                _phaseStartedAt = Time.time;
            }

            Wake();

            if (_belt != null)
            {
                _belt.SetActive(next == SeatPhase.Seated);
            }

            // The place the sitter left it may have arrived first, while the seat still followed them.
            if (!asServer && next != SeatPhase.Seated)
            {
                ApplyRest();
            }
        }

        /// <summary>
        /// Keeps the registry, and lets the sitter's controller pass through the seat's colliders while it sits. A seat going
        /// away (<paramref name="restoreCollisions"/> false) leaves them ignored: its sitter is still inside it, and the
        /// controller would climb onto it the moment it moved.
        /// </summary>
        private void SetSitter(GameObject sitter, bool restoreCollisions = true)
        {
            if (_sitter == sitter)
            {
                return;
            }

            if (_sitter != null)
            {
                if (restoreCollisions)
                {
                    IgnoreSeatColliders(_sitter, false);
                }

                SeatRegistry.Clear(_sitter, this);
            }

            _sitter = sitter;
            if (_sitter == null)
            {
                return;
            }

            SeatRegistry.Set(_sitter, this);
            IgnoreSeatColliders(_sitter, true);
        }

        private void IgnoreSeatColliders(GameObject body, bool ignore)
        {
            if (body == null || !body.TryGetComponent(out CharacterController controller))
            {
                return;
            }

            foreach (Collider seatCollider in Turns.GetComponentsInChildren<Collider>())
            {
                if (seatCollider != null && !seatCollider.isTrigger)
                {
                    Physics.IgnoreCollision(controller, seatCollider, ignore);
                }
            }
        }

        /// <summary>
        /// A seat follows its sitter on every peer once they're down (a fixed seat spins with them, a rolling one rolls too), after the body's root is drawn for the frame and before the body poses
        /// (<c>ProceduralGameBody</c>, order 5): the spot under the root, facing the way the body faces. The server's place is the
        /// one its network transform sends, where the seat stays when the sitter gets up.
        /// </summary>
        private bool Move()
        {
            CoastSpin(Time.deltaTime);
            if (IsServerInitialized && _phase.Value != SeatPhase.Empty && _occupant.Value == null)
            {
                // The sitter despawned (left the round, was gibbed): the seat is free.
                ServerRelease();
            }

            FollowSitter();
            if (IsServerInitialized)
            {
                // Sitting down or getting up while dropping off a belt, or a fixed chair whose belt went away.
                if (DeckSteps.IsRaised(Turns, _raised) && _phase.Value != SeatPhase.Empty && (_phase.Value != SeatPhase.Seated || (!_rolls && !SitterDragged())))
                {
                    DeckSteps.SettleShared(Turns, ref _raised, Time.deltaTime);
                }

                Bump.Step(Time.deltaTime);
            }

            return _phase.Value != SeatPhase.Empty || _baseSpin != 0f || _swivelSpin != 0f || (IsServerInitialized && !Bump.AtRest);
        }

        /// <summary>
        /// Server: a bump from another seat (<see cref="SeatBump"/>): <paramref name="kick"/> m/s and <paramref name="spin"/>
        /// degrees a second, on the seat moving at <paramref name="measured"/>. Empty, the seat slides (gliding on wheels) and
        /// spins; a sitter in a rolling seat glides and spins with it; a fixed seat with someone in it holds.
        /// </summary>
        internal void ServerKick(Vector3 kick, float spin, Vector3 measured)
        {
            Wake();
            if (_phase.Value == SeatPhase.Seated && _sitter != null)
            {
                if (_rolls && _sitter.TryGetComponent(out HumanoidLivingController controller))
                {
                    controller.ServerAddSeatPush(kick, SeatRules.MaxGlide, spin);
                }

                return;
            }

            if (_phase.Value != SeatPhase.Empty || !TryGetComponent(out Draggable draggable))
            {
                return;
            }

            // A slide its sweep stopped at the other seat has lost its speed already: it goes on at what the bump leaves it.
            Vector3 push = draggable.ServerSliding ? kick : measured + kick;
            float decay = _rolls ? SeatRules.LooseGlideDecayRate : ShoveRules.DecayRate;
            if (draggable.ServerPushSlide(push, decay, SeatRules.MaxGlide) && _rolls)
            {
                _baseSpin += 0.6f * spin;
                ObserversSpinSwivel(_swivelSpin + spin);
            }
        }

        /// <summary>Every peer: a seated sitter's seat turns and moves with them.</summary>
        private void FollowSitter()
        {
            if (_sitter == null || _phase.Value != SeatPhase.Seated || (!_rolls && !_spins))
            {
                return;
            }

            Transform turns = Turns;
            Transform body = _sitter.transform;
            Vector3 forward = Vector3.ProjectOnPlane(body.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-6f)
            {
                return;
            }

            // Turn the seat so its spot faces the body's way: the base no faster than its rate when the seat swivels on it, the
            // swivel the rest of the way. Then move it so the spot is over the root.
            float turn = SpotTurnTo(forward);
            if (_swivel != null)
            {
                // The base chases the seat until the seat sits square on it again (its own turn on the base back to none).
                float behind = turn + Mathf.DeltaAngle(0f, _swivel.localEulerAngles.y);
                float baseTurn = Mathf.Clamp(behind, -_baseTurnRate * Time.deltaTime, _baseTurnRate * Time.deltaTime);
                turns.rotation = Quaternion.AngleAxis(baseTurn, Vector3.up) * turns.rotation;
                _swivel.rotation = Quaternion.AngleAxis(SpotTurnTo(forward), Vector3.up) * _swivel.rotation;
            }
            else
            {
                turns.rotation = Quaternion.AngleAxis(turn, Vector3.up) * turns.rotation;
            }

            // Only a rolling seat goes where the sitter goes, or one whose sitter is dragged off in it; a fixed one's spot just
            // turns in place under them.
            if (_rolls || SitterDragged())
            {
                Vector3 offset = body.position - SitTransform.position;
                turns.position += new Vector3(offset.x, 0f, offset.z);
                DeckSteps.SettleShared(turns, ref _raised, Time.deltaTime, body.position.y);
                if (TryGetComponent(out Draggable draggable))
                {
                    draggable.ServerFollowDeck();
                }
            }
        }

        /// <summary>The sitter is dragged off in this seat: one that can be dragged itself (a chair, not a booth).</summary>
        private bool SitterDragged() =>
            _sitter != null && TryGetComponent(out Draggable _) && _sitter.TryGetComponent(out BodyDraggable body) && body.Dragged;

        /// <summary>The turn about up, degrees, that faces the spot along <paramref name="forward"/>.</summary>
        private float SpotTurnTo(Vector3 forward)
        {
            Vector3 spotForward = Vector3.ProjectOnPlane(SitTransform.forward, Vector3.up);
            return spotForward.sqrMagnitude > 1e-6f ? Vector3.SignedAngle(spotForward, forward, Vector3.up) : 0f;
        }

        /// <summary>
        /// Server: an empty rolling seat was shoved along <paramref name="direction"/> (<c>FurnitureShove</c>): it spins as it
        /// slides, the wheeled base and, faster, the seat on it (<see cref="SeatRules.ShoveBaseSpin"/>).
        /// </summary>
        public void ServerShoved(Vector3 direction)
        {
            if (!_rolls || _phase.Value != SeatPhase.Empty)
            {
                return;
            }

            float way = SeatRules.SpinFromPush(SitTransform.forward, direction);
            _baseSpin = way * SeatRules.ShoveBaseSpin;
            Wake();
            ObserversSpinSwivel(way * SeatRules.ShoveSwivelSpin);
        }

        [ObserversRpc(RunLocally = true)]
        private void ObserversSpinSwivel(float rate)
        {
            _swivelSpin = _swivel != null ? rate : 0f;
            Wake();
        }

        /// <summary>A shoved empty seat's spin coasting down; where the swivel stops is kept for late joiners.</summary>
        private void CoastSpin(float deltaTime)
        {
            if (_phase.Value != SeatPhase.Empty)
            {
                _baseSpin = _swivelSpin = 0f;
                return;
            }

            if (_baseSpin != 0f && IsServerInitialized)
            {
                Turns.rotation = Quaternion.AngleAxis(_baseSpin * deltaTime, Vector3.up) * Turns.rotation;
                _baseSpin = Mathf.MoveTowards(_baseSpin, 0f, SeatRules.LooseSpinFriction * deltaTime);
            }

            if (_swivelSpin != 0f && _swivel != null)
            {
                _swivel.localRotation = Quaternion.AngleAxis(_swivelSpin * deltaTime, Vector3.up) * _swivel.localRotation;
                _swivelSpin = Mathf.MoveTowards(_swivelSpin, 0f, SeatRules.LooseSpinFriction * deltaTime);
                if (_swivelSpin == 0f && IsServerInitialized)
                {
                    ServerKeepRest();
                }
            }
        }
    }
}
