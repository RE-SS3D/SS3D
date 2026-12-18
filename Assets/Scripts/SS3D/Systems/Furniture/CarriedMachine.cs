using System.Collections.Generic;
using FishNet;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Selection;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>Who carries a machine, and where it was left when nobody does any more.</summary>
    public struct CarryState
    {
        public const int Nobody = -1;

        /// <summary>The carrier's object id rather than the object: a client that doesn't see the carrier yet finds it later.</summary>
        public int CarrierId;

        public Vector3 LeftAt;
        public float LeftHeading;
    }

    /// <summary>
    /// A tabletop machine a body can carry in both hands once its <see cref="FloorBolts"/> are undone (construction.md,
    /// Carrying a machine). It stays the same networked object, so what is in it stays in it. The server takes it off its tile
    /// (<see cref="TileRelocation.TryLift"/>) and syncs the carrier; every peer then holds its own copy in front of that body.
    /// Hands knocked down, hurt or gone let it fall on the nearest free tile; with none (in space) it stays where it was let go.
    /// </summary>
    [RequireComponent(typeof(PlacedTileObject), typeof(FloorBolts))]
    public sealed class CarriedMachine : InteractionTargetNetworkBehaviour, IMovableTileObject, ICarriedLoad
    {
        [SerializeField]
        [Tooltip("Where the machine's base is held, from the carrier's feet: right, up, forward (m).")]
        private Vector3 _holdOffset = new(0f, 0.95f, 0.5f);

        [SerializeField]
        [Tooltip("Where the carrier's left hand goes, for the carry pose (not made yet).")]
        private Transform _leftGrip;

        [SerializeField]
        [Tooltip("Where the carrier's right hand goes, for the carry pose (not made yet).")]
        private Transform _rightGrip;

        private readonly SyncVar<CarryState> _state = new(new CarryState { CarrierId = CarryState.Nobody });
        private readonly List<Collider> _hiddenColliders = new();
        private readonly List<Selectable> _hiddenSelectables = new();
        private NetworkObject _carrier;
        private bool _inHands;
        private PutDownMachineInteraction _putDown;

        // A body with a player behind it lets go when the player leaves; a dummy never had one.
        private bool _carrierHadOwner;

        public bool IsCarried => _state.Value.CarrierId != CarryState.Nobody;

        /// <summary>The body carrying it, on every peer that can see that body.</summary>
        public NetworkObject Carrier => _carrier;

        public IPutDownLoadInteraction PutDown => _putDown ??= new PutDownMachineInteraction(this);

        public Transform LeftGrip => _leftGrip;

        public Transform RightGrip => _rightGrip;

        /// <summary>Where the carrier stands, or where it was let go when nobody carries it.</summary>
        internal Vector3 Feet => _carrier != null ? _carrier.transform.position : transform.position - (Vector3.up * _holdOffset.y);

        /// <summary>The way it faces when it is set down: towards its carrier.</summary>
        internal Direction Facing => FacingCarrier();

        private static TileMap Map => SubSystems.TryGet(out TileSubSystem tiles) ? tiles.CurrentMap : null;

        private PlacedTileObject Placed => GetComponent<PlacedTileObject>();

        /// <summary>
        /// Server: before the map is cleared, every carried machine goes back on a tile. One with no tile to go to is deleted when
        /// <paramref name="mapGoes"/>. A save doesn't settle them: <see cref="LiftedMachineSave"/> writes them in where they would land.
        /// </summary>
        public static void ServerSettleAll(bool mapGoes)
        {
            if (!InstanceFinder.IsServerStarted)
            {
                return;
            }

            List<CarriedMachine> all = new();
            SceneRegistry<CarriedMachine>.CopyTo(all);
            foreach (CarriedMachine machine in all)
            {
                if (machine == null || !machine.Placed.IsLifted)
                {
                    continue;
                }

                machine.ServerLetGo();
                if (mapGoes && machine.Placed.IsLifted)
                {
                    machine.ServerManager.Despawn(machine.NetworkObject);
                }
            }
        }

        public override void OnStartNetwork()
        {
            base.OnStartNetwork();
            SceneRegistry<CarriedMachine>.Register(this);
        }

        public override void OnStopNetwork()
        {
            SceneRegistry<CarriedMachine>.Unregister(this);
            CarryHands.Forget(this);
            base.OnStopNetwork();
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            new IInteraction[] { new LiftMachineInteraction(this) };

        public bool CanBeLiftedBy(Hand hand) => !IsCarried && FloorAnchor.IsLoose(this) && CarryHands.CanTakeHold(hand);

        /// <summary>Server: the body <paramref name="hand"/> belongs to takes it in both hands.</summary>
        public bool ServerLift(Hand hand)
        {
            Entity body = hand != null ? hand.GetComponentInParent<Entity>() : null;
            if (!IsServerInitialized || body == null || !CanBeLiftedBy(hand))
            {
                return false;
            }

            // Already off the map when the last carrier let go of it over no floor.
            if (!Placed.IsLifted && !TileRelocation.TryLift(Map, Placed))
            {
                return false;
            }

            _carrierHadOwner = body.Owner.IsValid;
            _state.Value = new CarryState { CarrierId = body.ObjectId };
            return true;
        }

        /// <summary>Server: the carrier stands it on <paramref name="cell"/>, facing them, still loose.</summary>
        public bool ServerPutDown(Vector2Int cell)
        {
            if (!IsServerInitialized || _carrier == null
                || !CarryRules.CanPutDown(Map, Placed, _carrier.transform.position, cell, FacingCarrier()))
            {
                return false;
            }

            return ServerStandOn(cell);
        }

        /// <summary>Server: it falls from the carrier's hands, or is left hanging from an earlier fall: to the nearest free tile, or where it is when there is none.</summary>
        public void ServerLetGo()
        {
            if (!IsServerInitialized || !Placed.IsLifted)
            {
                return;
            }

            if (CarryRules.TryFindNear(Map, Placed, Feet, FacingCarrier(), out Vector2Int cell) && ServerStandOn(cell))
            {
                return;
            }

            if (IsCarried)
            {
                ServerLeave();
            }
        }

        public void RequestPutDown() => CmdPutDown();

        /// <summary>The drop key: the tile in front of the body, else the nearest free one.</summary>
        [AuthorityCheck(AuthorityKind.ServerDerived, "only the body that carries it; the server picks the tile")]
        [ServerRpc(RequireOwnership = false)]
        private void CmdPutDown(NetworkConnection conn = null)
        {
            if (_carrier == null || !SubSystems.TryGet(out EntitySubSystem entities) || !entities.TryGetOwnedEntity(conn, out Entity entity)
                || entity.NetworkObject != _carrier)
            {
                return;
            }

            if (!ServerPutDown(CarryRules.CellInFront(_carrier.transform)))
            {
                ServerLetGo();
            }
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _state.OnChange += HandleStateChanged;
        }

        private void Update()
        {
            if (IsServerInitialized && IsCarried && !IsStillHeld())
            {
                ServerLetGo();
            }
        }

        // After the body's root is drawn for the frame, so the machine doesn't trail it.
        private void LateUpdate()
        {
            if (IsCarried && TryFindCarrier())
            {
                FollowCarrier();
            }
        }

        private Direction FacingCarrier() => FreeTile.Facing(_carrier != null ? _carrier.transform.eulerAngles.y + 180f : transform.eulerAngles.y, out _);

        private bool ServerStandOn(Vector2Int cell)
        {
            if (!TileRelocation.TrySetDown(Map, Placed, cell, FacingCarrier()))
            {
                return false;
            }

            ServerLeave();
            return true;
        }

        private void ServerLeave()
        {
            _state.Value = new CarryState
            {
                CarrierId = CarryState.Nobody, LeftAt = transform.position, LeftHeading = transform.eulerAngles.y,
            };
        }

        /// <summary>Server: the carrier is there, upright, with both arms working, and still has its player.</summary>
        private bool IsStillHeld()
        {
            if (!TryFindCarrier() || !_carrier.IsSpawned || (_carrierHadOwner && !_carrier.Owner.IsValid)
                || !_carrier.TryGetComponent(out Hands hands)
                || (_carrier.TryGetComponent(out Ragdoll ragdoll) && ragdoll.IsDowned))
            {
                return false;
            }

            foreach (Hand hand in hands.PlayerHands)
            {
                if (hand == null || !hand.CanUseHand)
                {
                    return false;
                }
            }

            return true;
        }

        private void HandleStateChanged(CarryState previous, CarryState next, bool asServer)
        {
            CarryHands.Forget(this);
            _carrier = null;
            bool carried = next.CarrierId != CarryState.Nobody;
            SetInHands(carried);
            if (carried)
            {
                if (TryFindCarrier())
                {
                    FollowCarrier();
                }
            }
            else if (previous.CarrierId != CarryState.Nobody)
            {
                transform.SetPositionAndRotation(next.LeftAt, Quaternion.Euler(0f, next.LeftHeading, 0f));
            }
        }

        private bool TryFindCarrier()
        {
            if (_carrier != null)
            {
                return true;
            }

            int id = _state.Value.CarrierId;
            bool found = IsServerInitialized
                ? ServerManager.Objects.Spawned.TryGetValue(id, out _carrier)
                : ClientManager.Objects.Spawned.TryGetValue(id, out _carrier);
            if (!found || _carrier == null)
            {
                return false;
            }

            CarryHands.Set(_carrier, this);
            return true;
        }

        private void FollowCarrier()
        {
            Transform body = _carrier.transform;
            transform.SetPositionAndRotation(body.TransformPoint(_holdOffset), body.rotation * Quaternion.Euler(0f, 180f, 0f));
        }

        /// <summary>In the hands it is in nobody's way: no colliders, and the cursor looks past it at where it could go.</summary>
        private void SetInHands(bool inHands)
        {
            if (_inHands == inHands)
            {
                return;
            }

            _inHands = inHands;
            if (inHands)
            {
                foreach (Collider each in GetComponentsInChildren<Collider>(true))
                {
                    if (each.enabled)
                    {
                        each.enabled = false;
                        _hiddenColliders.Add(each);
                    }
                }

                foreach (Selectable each in GetComponentsInChildren<Selectable>(true))
                {
                    if (each.enabled)
                    {
                        each.enabled = false;
                        _hiddenSelectables.Add(each);
                    }
                }

                return;
            }

            foreach (Collider each in _hiddenColliders)
            {
                if (each != null)
                {
                    each.enabled = true;
                }
            }

            foreach (Selectable each in _hiddenSelectables)
            {
                if (each != null)
                {
                    each.enabled = true;
                }
            }

            _hiddenColliders.Clear();
            _hiddenSelectables.Clear();
        }

        private sealed class LiftMachineInteraction : IInteraction, INarratedInteraction
        {
            private readonly CarriedMachine _machine;

            public LiftMachineInteraction(CarriedMachine machine)
            {
                _machine = machine;
            }

            // Below the machine's own verbs: a click on a charger takes the cell out first.
            public int Priority => -5;

            public string GetName(InteractionEvent interactionEvent) => "Pick up";

            public string GetGenericName() => "LiftMachine";

            public Sprite GetIcon(InteractionEvent interactionEvent) => Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Take);

            public bool CanInteract(InteractionEvent interactionEvent) => _machine != null && interactionEvent.Source is Hand hand
                && _machine.CanBeLiftedBy(hand) && InteractionExtensions.RangeCheck(interactionEvent);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                _machine.ServerLift(interactionEvent.Source as Hand);
                return false;
            }

            public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
            {
                narration = new InteractionNarration(ActionMessageKeys.LiftMachine, (byte)ActionVisibility.Public,
                    InteractionNarration.ActorOf(interactionEvent), _machine.NetworkObject, null);
                return _machine.IsCarried && narration.Actor != null;
            }
        }
    }
}
