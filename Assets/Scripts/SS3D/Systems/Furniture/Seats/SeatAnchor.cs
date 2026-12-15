using Coimbra.Services.Events;
using Coimbra.Services.PlayerLoopEvents;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Humanoid.Body;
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

        [Tooltip("The object a move key turns while someone sits (the chair's root). The seat's network object when unset.")]
        [SerializeField] private Transform _turns;

        private readonly SyncVar<NetworkObject> _occupant = new();
        private readonly SyncVar<SeatPhase> _phase = new();
        /// <summary>The yaw a move key turned the seat to, degrees; every peer turns <see cref="Turns"/> toward it while someone sits.</summary>
        private readonly SyncVar<float> _turnYaw = new();

        private GameObject _sitter;
        private float _phaseStartedAt;
        private StandUpInteraction _standUp;
        private SitInteraction _sit;

        public Transform SitTransform => _sitTransform != null ? _sitTransform : transform;

        /// <summary>The object that turns with the sitter.</summary>
        public Transform Turns => _turns != null ? _turns : NetworkObject != null ? NetworkObject.transform : transform;

        public bool Exists => this != null;

        public SeatPhase Phase => _phase.Value;

        public string PoseId => _poseId;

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

        private void Reset()
        {
            _sitTransform = transform;
        }

        protected override void OnAwake()
        {
            base.OnAwake();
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
            _turnYaw.Value = Turns.eulerAngles.y;
            _occupant.Value = body;
            _phase.Value = SeatPhase.SittingDown;
        }

        public void ServerSetPhase(SeatPhase phase) => _phase.Value = phase;

        /// <summary>Server: the sitter has gone.</summary>
        public void ServerRelease()
        {
            _phase.Value = SeatPhase.Empty;
            _occupant.Value = null;
        }

        /// <summary>Server: a move key turns the seat to <paramref name="yaw"/> degrees.</summary>
        public void ServerTurnTo(float yaw) => _turnYaw.Value = yaw;

        /// <summary>Where the seat's spot will be once <see cref="Turns"/> has turned to <paramref name="yaw"/>.</summary>
        public Vector3 SpotAtYaw(float yaw)
        {
            Transform turns = Turns;
            Quaternion by = Quaternion.Euler(0f, yaw - turns.eulerAngles.y, 0f);
            return turns.position + (by * (SitTransform.position - turns.position));
        }

        private void HandleOccupantChanged(NetworkObject previous, NetworkObject next, bool asServer)
        {
            // A host gets every change twice (as server and as client): the second finds it already set.
            SetSitter(next != null ? next.gameObject : null);
        }

        private void HandlePhaseChanged(SeatPhase previous, SeatPhase next, bool asServer)
        {
            if (previous != next)
            {
                _phaseStartedAt = Time.time;
            }
        }

        /// <summary>Keeps the registry, and lets the sitter's controller pass through the seat's colliders while it sits.</summary>
        private void SetSitter(GameObject sitter)
        {
            if (_sitter == sitter)
            {
                return;
            }

            if (_sitter != null)
            {
                IgnoreSeatColliders(_sitter, false);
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

        private void HandleUpdate(ref EventContext context, in UpdateEvent e)
        {
            if (IsServerInitialized && _phase.Value != SeatPhase.Empty && _occupant.Value == null)
            {
                // The sitter despawned (left the round, was gibbed): the seat is free.
                ServerRelease();
            }

            if (_sitter == null)
            {
                return;
            }

            // Every peer turns the seat toward the yaw a move key set, at the same rate, while someone sits.
            Transform turns = Turns;
            float yaw = turns.eulerAngles.y;
            float target = _turnYaw.Value;
            if (Mathf.Abs(Mathf.DeltaAngle(yaw, target)) > 0.01f)
            {
                float next = Mathf.MoveTowardsAngle(yaw, target, SeatRules.TurnRate * Time.deltaTime);
                turns.rotation = Quaternion.Euler(turns.eulerAngles.x, next, turns.eulerAngles.z);
            }
        }
    }
}
