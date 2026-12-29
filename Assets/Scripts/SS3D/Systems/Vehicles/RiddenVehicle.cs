using System.Linq;
using Coimbra.Services.Events;
using Coimbra.Services.PlayerLoopEvents;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Driving;
using SS3D.Systems.Entities.Shoving;
using SS3D.Systems.Furniture;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Vehicles
{
    /// <summary>
    /// Something ridden and driven (cleaning.md §4a, /tg/ <c>/obj/vehicle/ridden</c>). The body runs the getting on and off as
    /// for a seat (<see cref="ISeat"/>), but its root stands at the vehicle's centre while it rides, so what the vehicle meets
    /// is what the body's step meets, and the rider is drawn on the footplates (<see cref="SitTransform"/>). The body's step is
    /// the one that counts; the vehicle follows it on every peer and stays where it was left.
    /// </summary>
    public sealed class RiddenVehicle : InteractionTargetNetworkBehaviour, IVehicle, IDragLock, IShoveTarget, IKeepsContents
    {
        private const string RiddenLayer = "Characters";

        [SerializeField]
        private VehicleProfile _profile;

        [SerializeField]
        [Tooltip("Where the rider stands, facing the way they face.")]
        private Transform _sitTransform;

        [SerializeField]
        [Tooltip("Where the rider's hips go, from that spot, metres.")]
        private Vector3 _hipsOffset = new(0f, 1f, 0f);

        [SerializeField]
        [Tooltip("The whole-body pose the rider takes, by its id in the seat pose library.")]
        private string _poseId = "Janicart";

        [SerializeField]
        [Tooltip("Needs a key in this to drive. None, and it drives without.")]
        private VehicleIgnition _ignition;

        [SerializeField]
        [Tooltip("Its bars, which the rider's hands go with. None, and the hands stay where the pose has them.")]
        private VehicleSteering _steering;

        /// <summary>FishNet takes a rate of exactly 0 for "none given" and uses 0.1 s.</summary>
        private const float EveryTick = 0.001f;

        private readonly SyncVar<NetworkObject> _occupant = new(new SyncTypeSettings(EveryTick));
        private readonly SyncVar<SeatPhase> _phase = new(new SyncTypeSettings(EveryTick));

        private GameObject _sitter;
        private Collider[] _solids;
        private int[] _solidLayers;
        private IVehicleRoom _room;

        /// <summary>It is up on a belt or the like (<see cref="IDeckStep"/>), or not back down off it yet.</summary>
        private bool _raised;
        private IInteraction[] _interactions;

        public VehicleProfile Profile => _profile;

        public IVehicleRoom Room => _room ??= new VehicleRoom(this);

        public Vector3 RiderOffset
        {
            get
            {
                Vector3 rider = transform.InverseTransformPoint(SitTransform.position);
                return new Vector3(rider.x, 0f, rider.z);
            }
        }

        public bool MayDrive => _ignition == null || _ignition.HasKey;

        public bool Exists => this != null && isActiveAndEnabled
            && !(TryGetComponent(out PlacedTileObject placed) && placed.IntegrityStage == StructuralIntegrityStage.Destroyed);

        public SeatPhase Phase => _phase.Value;

        public GameObject Sitter => _sitter;

        public Transform SitTransform => _sitTransform != null ? _sitTransform : transform;

        public Vector3 RootPosition => transform.position;

        public Transform Turns => transform;

        /// <summary>Neither: the chairs' rolling, spinning, sprays and bumps leave a vehicle alone.</summary>
        public bool Rolls => false;

        public bool Spins => false;

        /// <summary>Someone who pulls its rider pulls them off it.</summary>
        public bool ComesAlong => false;

        public string PoseId => _poseId;

        public Vector3 HipsPosition => SitTransform.TransformPoint(_hipsOffset);

        public Quaternion Facing => Quaternion.Euler(0f, transform.eulerAngles.y, 0f);

        public bool TryGetHandles(out Vector3 pivot, out Quaternion turned)
        {
            pivot = default;
            turned = Quaternion.identity;
            return _steering != null && _steering.TryGetBars(out pivot, out turned);
        }

        /// <summary>The rider faces ahead, whatever they aim at.</summary>
        public bool TryGetAimArc(out AimArc arc)
        {
            arc = _profile.AimArc;
            return true;
        }

        /// <summary>A ridden vehicle isn't pulled or slid from under its rider.</summary>
        public bool DragLocked => _phase.Value != SeatPhase.Empty;

        /// <summary>Someone pulls it along; nobody gets on until they let go.</summary>
        public bool IsPulled => TryGetComponent(out Draggable draggable) && draggable.Dragged;

        Transform IShoveTarget.Root => transform;

        /// <summary>Where the rider stands already, further back, then either side.</summary>
        public Vector3[] ExitSpots(Vector3 spot)
        {
            Vector3 back = -(Facing * Vector3.forward);
            Vector3 right = Facing * Vector3.right;
            float side = _profile.Radius + SeatRules.ExitDistance;
            return new[] { spot, spot + (back * SeatRules.ExitDistance), spot - (right * side), spot + (right * side) };
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _solids = GetComponentsInChildren<Collider>(true).Where(solid => !solid.isTrigger).ToArray();
            _solidLayers = _solids.Select(solid => solid.gameObject.layer).ToArray();
            _occupant.OnChange += HandleOccupantChanged;
            _phase.OnChange += HandlePhaseChanged;
        }

        protected override void OnStart()
        {
            base.OnStart();
            AddHandle(UpdateEvent.AddListener(HandleUpdate));
        }

        public override void OnStopNetwork()
        {
            base.OnStopNetwork();
            SetSitter(null);
        }

        protected override void OnDestroyed()
        {
            base.OnDestroyed();
            SetSitter(null);
        }

        /// <summary>Ride and Get off; and F on the vehicle, which knocks its rider off as F on a chair does.</summary>
        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[] { new RideInteraction(this), new GetOffInteraction(this), new ShoveInteraction(this) };

        public bool CanBeShovedBy(Transform shover) =>
            _phase.Value != SeatPhase.Empty && _sitter != null && shover != null && shover.gameObject != _sitter;

        public void ServerShove(Transform shover, Vector3 direction) => BodyShove.ServerKnockOutOfSeat(_sitter, shover);

        public void ServerOccupy(NetworkObject body)
        {
            // Still sliding from a shove, it would leave its rider behind while they get on.
            if (TryGetComponent(out Draggable draggable))
            {
                draggable.ServerStopSlide();
            }

            _occupant.Value = body;
            _phase.Value = SeatPhase.SittingDown;
        }

        public void ServerSetPhase(SeatPhase phase)
        {
            ServerPark(phase);
            _phase.Value = phase;
        }

        public void ServerRelease()
        {
            ServerPark(SeatPhase.Empty);
            _phase.Value = SeatPhase.Empty;
            _occupant.Value = null;
        }

        public void ServerWarnNoKey()
        {
            if (_ignition != null)
            {
                _ignition.ServerWarnNoKey(_occupant.Value);
            }
        }

        /// <summary>Server: it stops following its rider here, so this is where it stays.</summary>
        private void ServerPark(SeatPhase next)
        {
            if (IsServerInitialized && _phase.Value == SeatPhase.Seated && next != SeatPhase.Seated)
            {
                VehicleParking.ServerClear(transform, _solids);
            }
        }

        private void HandleOccupantChanged(NetworkObject previous, NetworkObject next, bool asServer) =>
            SetSitter(next != null ? next.gameObject : null);

        /// <summary>
        /// Ridden, its boxes go on the bodies' layer: walkers pass through them, held off by the soft contact between bodies
        /// instead, for every peer draws the vehicle in a slightly different place.
        /// </summary>
        private void HandlePhaseChanged(SeatPhase previous, SeatPhase next, bool asServer)
        {
            bool ridden = next != SeatPhase.Empty;
            int layer = LayerMask.NameToLayer(RiddenLayer);
            for (int i = 0; i < _solids.Length; i++)
            {
                if (_solids[i] != null)
                {
                    _solids[i].gameObject.layer = ridden ? layer : _solidLayers[i];
                }
            }
        }

        private void SetSitter(GameObject sitter)
        {
            // A host gets every change twice, as server and as client.
            if (_sitter == sitter)
            {
                return;
            }

            if (_sitter != null)
            {
                SeatRegistry.Clear(_sitter, this);
            }

            _sitter = sitter;
            if (_sitter != null)
            {
                SeatRegistry.Set(_sitter, this);
            }
        }

        /// <summary>Every peer, once the body's root is drawn for the frame and before the body poses (<c>ProceduralGameBody</c>, order 5).</summary>
        private void LateUpdate()
        {
            if (_sitter == null || _phase.Value != SeatPhase.Seated)
            {
                // Getting on or off while dropping off a belt (empty vehicles settle in Draggable).
                if (IsRaised && _phase.Value != SeatPhase.Empty && IsServerInitialized)
                {
                    SettleDeck(Time.deltaTime);
                }

                return;
            }

            Transform body = _sitter.transform;
            transform.SetPositionAndRotation(new Vector3(body.position.x, transform.position.y, body.position.z), Quaternion.Euler(0f, body.eulerAngles.y, 0f));
            SettleDeck(Time.deltaTime, body.position.y);
            if (TryGetComponent(out Draggable draggable))
            {
                draggable.ServerFollowDeck();
            }
        }

        private bool IsRaised => TryGetComponent(out Draggable draggable) ? draggable.Raised : _raised;

        private void SettleDeck(float seconds, float heldAt = float.NegativeInfinity)
        {
            if (TryGetComponent(out Draggable draggable))
            {
                draggable.SettleDeck(seconds, heldAt);
            }
            else
            {
                DeckSteps.Settle(transform, ref _raised, seconds, heldAt);
            }
        }

        private void HandleUpdate(ref EventContext context, in UpdateEvent e)
        {
            // The rider despawned (left the round, was gibbed).
            if (IsServerInitialized && _phase.Value != SeatPhase.Empty && _occupant.Value == null)
            {
                ServerRelease();
            }
        }
    }
}
