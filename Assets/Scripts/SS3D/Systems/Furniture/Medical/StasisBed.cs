using Coimbra.Services.Events;
using Coimbra.Services.PlayerLoopEvents;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture.Medical
{
    /// <summary>
    /// The sleeper as a stasis bed (design health.md §6; /tg/ <c>/obj/machinery/stasis</c> in a lidded body): a glass cover
    /// hinged at the hood that someone swings open and shut (it never shuts by itself), one patient lying on it, and, while
    /// it is shut and powered, stasis: the server's health tick
    /// passes the patient by, so nothing about them gets worse. The patient is held as a disposal unit holds a rider
    /// (<see cref="IBodyStow"/>), but in the open, and every peer poses them flat (<see cref="LyingPose"/>).
    /// </summary>
    [DefaultExecutionOrder(500)] // the lying pose goes over what the procedural body posed (order 10)
    public sealed class StasisBed : NetworkActor, IInteractionTarget
    {
        private const float LidSeconds = 0.7f;

        /// <summary>How far the cover swings up about its hinge: its foot clears a body on the mattress and standing hands.</summary>
        private const float OpenDegrees = 50f;

        /// <summary>The solid box's height with the cover open: the mattress, so whoever lies on it can be reached.</summary>
        private const float OpenColliderHeight = 0.42f;

        /// <summary>Where the patient's root stays, in the bed's space: the floor under the middle of the mattress.</summary>
        private static readonly Vector3 HoldSpot = new(0f, 0f, 0.4f);

        /// <summary>Where someone getting off can stand, in the bed's space: either side, then past the foot, then behind.</summary>
        private static readonly Vector3[] ExitSpots =
        {
            new(0.95f, 0f, 0.5f), new(-0.95f, 0f, 0.5f), new(0f, 0f, 2f), new(0f, 0f, -0.95f),
        };

        [Tooltip("A lying body's standing root: at its soles, its up toward the head end and its forward up off the mattress.")]
        [SerializeField] private Transform _layAnchor;

        [Tooltip("The glass cover, its pivot on the hinge at the hood: it swings about its own X, the foot end lifting.")]
        [SerializeField] private Transform _cover;

        [Tooltip("The bed's solid box, lowered to the mattress while the cover is open.")]
        [SerializeField] private BoxCollider _solid;

        private readonly SyncVar<bool> _open = new();
        private readonly SyncVar<NetworkObject> _occupant = new();

        private readonly LyingPose _pose = new();
        private StasisBedStow _stow;
        private MachinePowerConsumer _power;
        private IInteraction[] _interactions;
        private GameObject _held;
        private Quaternion _shut = Quaternion.identity;
        private float _lid;
        private float _colliderHeight;

        public bool IsOpen => _open.Value;

        /// <summary>The body lying on the bed, or null.</summary>
        public NetworkObject Occupant => _occupant.Value != null ? _occupant.Value : null;

        public bool Powered => _power == null || _power.PowerStatus == PowerStatus.Powered;

        /// <summary>Stasis runs: someone lies on it, the cover is shut and it has power.</summary>
        public bool StasisActive => Occupant != null && !_open.Value && Powered && !Wrecked;

        /// <summary>Where the patient's root stays while they lie here.</summary>
        internal Vector3 HoldPosition => transform.TransformPoint(HoldSpot);

        private bool Wrecked => TryGetComponent(out PlacedTileObject placed)
            && placed.IntegrityStage == StructuralIntegrityStage.Destroyed;

        protected override void OnAwake()
        {
            base.OnAwake();
            _stow = new StasisBedStow(this);
            _power = GetComponent<MachinePowerConsumer>();
            _shut = _cover != null ? _cover.localRotation : Quaternion.identity;
            _colliderHeight = _solid != null ? _solid.size.y : 0f;
        }

        protected override void OnStart()
        {
            base.OnStart();
            AddHandle(UpdateEvent.AddListener(HandleUpdate));
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            // Joined with the cover already open: no swing.
            _lid = _open.Value ? 1f : 0f;
            ShowLid();
        }

        public override void OnStopNetwork()
        {
            base.OnStopNetwork();
            Hold(null);
        }

        protected override void OnDestroyed()
        {
            base.OnDestroyed();
            Hold(null);
        }

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            return _interactions ??= new IInteraction[]
            {
                new StasisBedCoverInteraction(this),
                new StasisBedPushOpenInteraction(this),
                new StasisBedGetUpInteraction(this),
                new StasisBedLieInteraction(this),
                new StasisBedPlaceInteraction(this),
                new StasisBedTakeOffInteraction(this),
            };
        }

        /// <summary>Server: swings the cover open or shut.</summary>
        public void ServerSetOpen(bool open)
        {
            if (IsServerInitialized && !Wrecked)
            {
                _open.Value = open;
            }
        }

        /// <summary>Server: <paramref name="body"/> lies down here, the cover still open. False when it can't.</summary>
        public bool ServerTryPut(GameObject body)
        {
            if (!IsServerInitialized || Wrecked || body == null || !_open.Value || Occupant != null
                || StowRegistry.IsStowed(body) || !body.TryGetComponent(out NetworkObject patient))
            {
                return false;
            }

            if (body.TryGetComponent(out HumanoidBodyStateMachine state))
            {
                state.ServerGetOutOfSeat();
            }

            if (body.TryGetComponent(out BodyDraggable draggable) && draggable.Dragged)
            {
                draggable.ServerSetDrag(false, draggable.DraggerObject.transform);
            }

            _occupant.Value = patient;
            Hold(body);
            Move(body, HoldPosition, transform.rotation);
            return true;
        }

        /// <summary>Server: the patient comes off the open bed, to the free spot beside it nearest <paramref name="near"/>.</summary>
        public bool ServerTryTakeOff(Vector3 near)
        {
            NetworkObject patient = Occupant;
            if (!IsServerInitialized || patient == null || !_open.Value)
            {
                return false;
            }

            if (!TryFindExit(patient.transform, near, out Vector3 exit))
            {
                // Boxed in, the patient stays on the open bed. A wrecked bed or a drag takes them off all the same.
                if (!Wrecked && !IsDragged(patient))
                {
                    return false;
                }

                exit = near;
            }

            Vector3 away = exit - HoldPosition;
            away.y = 0f;
            _occupant.Value = null;
            Move(patient.gameObject, exit, Quaternion.LookRotation(away.sqrMagnitude > 0.01f ? away : transform.forward));
            Hold(null);
            return true;
        }

        /// <summary>The patient's owner holds the run key: it pushes a shut cover open, and held again gets up.</summary>
        internal void RequestGetUp()
        {
            NetworkObject patient = Occupant;
            if (patient == null)
            {
                return;
            }

            if (IsServerInitialized)
            {
                ServerGetUp(patient);
            }
            else
            {
                CmdGetUp(patient);
            }
        }

        /// <summary>Whether <paramref name="body"/> is the patient and awake enough to open the cover or get up.</summary>
        internal bool IsAwakePatient(NetworkObject body) => body != null && Occupant == body
            && body.TryGetComponent(out Ragdoll ragdoll) && !ragdoll.IsKnockedDown; // Downed can; out cold and dead can't

        [AuthorityCheck(AuthorityKind.OwnerOfArgument)]
        [ServerRpc(RequireOwnership = false)]
        private void CmdGetUp(NetworkObject patient, NetworkConnection sender = null)
        {
            if (patient != null && sender != null && patient.Owner == sender)
            {
                ServerGetUp(patient);
            }
        }

        // One step at a time: a shut cover is only pushed open, and getting off an open bed is asked for again. The
        // unconscious and the dead can do neither (/tg/).
        internal void ServerGetUp(NetworkObject patient)
        {
            if (!IsServerInitialized || !IsAwakePatient(patient))
            {
                return;
            }

            if (!_open.Value)
            {
                ServerSetOpen(true);
                return;
            }

            ServerTryTakeOff(patient.transform.position);
        }

        private void HandleUpdate(ref EventContext context, in UpdateEvent e)
        {
            if (IsServerInitialized)
            {
                ServerTick();
            }

            // Every peer holds whoever the server says lies here.
            Hold(Occupant != null ? Occupant.gameObject : null);
            TickLid(Time.deltaTime);
        }

        private void ServerTick()
        {
            // The patient despawned (left the round, was gibbed), or the bed was wrecked under them.
            if (!ReferenceEquals(_occupant.Value, null) && _occupant.Value == null)
            {
                _occupant.Value = null;
            }
            else if (Occupant != null && (Wrecked || IsDragged(Occupant)))
            {
                // Grabbed off the open bed: the drag takes them, from the dragger's side so the bed isn't between them.
                _open.Value = true;
                Transform dragger = IsDragged(Occupant) ? Occupant.GetComponent<BodyDraggable>().DraggerObject.transform : null;
                ServerTryTakeOff(dragger != null ? dragger.position : Occupant.transform.position);
            }

            if (_power != null)
            {
                _power.isIdle = !StasisActive;
            }
        }

        private static bool IsDragged(NetworkObject patient) =>
            patient.TryGetComponent(out BodyDraggable draggable) && draggable.Dragged;

        private void LateUpdate()
        {
            if (_layAnchor != null)
            {
                _pose.Apply(_layAnchor, Time.deltaTime);
            }
        }

        /// <summary>This peer holds <paramref name="body"/> (null: nobody), letting go of whoever it held before.</summary>
        private void Hold(GameObject body)
        {
            if (ReferenceEquals(_held, body))
            {
                return;
            }

            if (!ReferenceEquals(_held, null))
            {
                bool down = _held != null && _held.TryGetComponent(out Ragdoll ragdoll) && ragdoll.IsKnockedDown;
                StowRegistry.Clear(_held);
                // A limp body is its ragdoll's again at once; a standing one eases up off the mattress.
                _pose.Release(ease: !down);
            }

            _held = body;
            if (body != null)
            {
                _pose.Take(body);
                StowRegistry.Set(body, _stow);
            }
        }

        private static void Move(GameObject body, Vector3 position, Quaternion rotation)
        {
            if (body.TryGetComponent(out Ragdoll ragdoll) && ragdoll.IsKnockedDown)
            {
                StowRegistry.Place(body, position);
                return;
            }

            BodyMover.ServerTeleport(body, position, rotation);
        }

        private bool TryFindExit(Transform patient, Vector3 near, out Vector3 exit)
        {
            const float radius = 0.25f;
            int mask = StationBounds.WithoutCeiling(~0);
            exit = HoldPosition;
            float bestDistance = float.PositiveInfinity;
            foreach (Vector3 spot in ExitSpots)
            {
                Vector3 candidate = transform.TransformPoint(spot);
                float distance = (candidate - near).sqrMagnitude;
                if (distance >= bestDistance)
                {
                    continue;
                }

                bool blocked = false;
                foreach (Collider hit in Physics.OverlapCapsule(candidate + (Vector3.up * (radius + 0.05f)),
                    candidate + (Vector3.up * 1.6f), radius, mask, QueryTriggerInteraction.Ignore))
                {
                    if (!hit.transform.IsChildOf(patient))
                    {
                        blocked = true;
                        break;
                    }
                }

                if (!blocked)
                {
                    exit = candidate;
                    bestDistance = distance;
                }
            }

            return bestDistance < float.PositiveInfinity;
        }

        private void TickLid(float deltaTime)
        {
            float target = _open.Value ? 1f : 0f;
            if (!Mathf.Approximately(_lid, target))
            {
                _lid = Mathf.MoveTowards(_lid, target, deltaTime / LidSeconds);
                ShowLid();
            }
        }

        private void ShowLid()
        {
            if (_cover != null)
            {
                _cover.localRotation = _shut * Quaternion.Euler(-Mathf.SmoothStep(0f, OpenDegrees, _lid), 0f, 0f);
            }

            if (_solid == null)
            {
                return;
            }

            // The box keeps its foot on the floor. Open as soon as the cover starts to, shut once it has closed.
            float height = _lid > 0f ? OpenColliderHeight : _colliderHeight;
            Vector3 size = _solid.size;
            Vector3 center = _solid.center;
            center.y += (height - size.y) * 0.5f;
            size.y = height;
            _solid.size = size;
            _solid.center = center;
        }
    }
}
