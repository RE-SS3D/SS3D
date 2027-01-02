using System.Collections.Generic;
using FishNet.Object;
using SS3D.Core.Behaviours;
using SS3D.Core;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary>How hard a mass driver throws (/tg/ <c>power</c>), pure so EditMode tests it.</summary>
    public static class MassDriverRules
    {
        /// <summary>/tg/ <c>mass_driver</c> console limits.</summary>
        public const float LowestPower = 0.25f;
        public const float HighestPower = 16f;

        /// <summary>A throw's speed at power 1, m/s: about /tg/'s ten tiles over a station floor.</summary>
        private const float Speed = 11f;

        /// <summary>Every step up throws harder, and the highest at 30 m/s: faster, things would go through walls.</summary>
        private const float Growth = 0.362f;

        public static float SpeedFor(float power) => Speed * Mathf.Pow(Mathf.Clamp(power, LowestPower, HighestPower), Growth);
    }

    /// <summary>
    /// The mass driver (/tg/ <c>machinery/mass_driver</c>, design disposal.md "The trash room"): flings everything on its plate
    /// the way it faces, people too, however much there is. Items a belt brings wait on it in a heap (<see cref="BeltRide"/>). A button or a launch console with its link number sets it off.
    /// </summary>
    [RequireComponent(typeof(MachineLink))]
    public sealed class MassDriver : NetworkBehaviour, IDeckStep, IItemCarrier
    {
        /// <summary>The plate's top over the tile, metres.</summary>
        private const float Top = 0.165f;
        private const float FurnitureDecay = 1.1f;

        /// <summary>Things fired together leave a little apart, by this share of the speed.</summary>
        private const float Spread = 0.12f;

        /// <summary>From the back of its heap to well beyond the door in front of it and the wall round that, metres.</summary>
        private const float ClearOfDoor = 2.9f;

        /// <summary>How far off its middle things come to rest, metres, and how fast they go there, per second and m/s.</summary>
        private const float Heap = 0.25f;
        private const float GatherRate = 5f;
        private const float GatherSpeed = 2f;
        private const float GatherGrip = 30f;
        private const float AtMiddle = 0.05f;
        private const float LookSeconds = 0.1f;

        /// <summary>What it threw is left alone this long.</summary>
        private const float AfterShotSeconds = 0.2f;

        /// <summary>The pusher's stroke: out in a blink, back in its own time.</summary>
        private const float Stroke = 0.62f;
        private const float OutSeconds = 0.07f;
        private const float BackSeconds = 0.9f;

        [SerializeField] private MachinePowerConsumer _power;
        [SerializeField] private BoxCollider _plate;

        /// <summary>The plate and the doorway in front of it: air rushing out drags things off the plate into that.</summary>
        [SerializeField] private BoxCollider _throw;
        [SerializeField] private Transform _pusher;

        private readonly MachineSpot _spot = new();
        private readonly CarrierEdge _edge = new();
        private float _nextLook;
        private float _nextGather;
        private float _firedAt = float.NegativeInfinity;
        private bool _moving;
        private Vector3 _pusherRest;

        private void Awake() => _pusherRest = _pusher.localPosition;

        private void OnEnable() => SceneRegistry<IDeckStep>.Register(this);

        private void OnDisable() => SceneRegistry<IDeckStep>.Unregister(this);

        public override void OnStartServer()
        {
            base.OnStartServer();
            Draggable.ServerWakeOver(this);
        }

        public bool TryGetTop(Vector3 position, out float height)
        {
            height = transform.position.y + Top;
            Vector3 local = transform.InverseTransformPoint(position);
            return Mathf.Abs(local.x) <= 0.5f && Mathf.Abs(local.z) <= 0.5f;
        }

        float IItemCarrier.TopHeight => transform.position.y + Top;

        Vector3 IItemCarrier.CarryAt(Vector3 position, Vector2 scatter, out float turn)
        {
            turn = 0f;
            Vector3 place = transform.position + (transform.right * (scatter.x * Heap)) + (transform.forward * (scatter.y * Heap));
            Vector3 way = place - position;
            way.y = 0f;
            return Vector3.ClampMagnitude(way * GatherRate, GatherSpeed);
        }

        /// <summary>Server: a crate or the like waits on it to be thrown.</summary>
        public bool HoldsFurniture => _spot.Furniture.Count > 0;

        /// <summary>Server: throws what is on the plate at <paramref name="power"/>. False without electricity.</summary>
        public bool ServerFire(float power)
        {
            if (this.RefuseOnClient()) return false;
            if (_power.PowerStatus != PowerStatus.Powered)
            {
                return false;
            }

            _power.UseMachineOnce();
            _nextLook = _nextGather = Time.time + AfterShotSeconds;
            float speed = MassDriverRules.SpeedFor(power);
            Vector3 way = transform.forward;
            TileCoord own = TileMaps.TileOf(transform);
            bool shut = ConveyorBelt.IsShut(own, ConveyorBelt.TileAt(transform.position + way, own.MapId));
            _spot.Look(shut ? _plate : _throw);
            foreach (Item item in _spot.Items)
            {
                Vector3 throwing = way * (speed * Random.Range(1f - Spread, 1f + Spread));
                if (shut)
                {
                    item.ServerLaunch(throwing, Vector3.zero, continuous: true);
                }
                else
                {
                    BeltRide.ServerFling(item, throwing, ClearOfDoor / throwing.magnitude);
                }
            }

            List<Draggable> vehicles = null;
            foreach (Entity person in _spot.Bodies)
            {
                // A ridden vehicle is drag-locked until the blast knocks its rider off; remember it so it flies too.
                ISeat seat = SeatRegistry.TryGetSeatOf(person.gameObject, out ISeat ridden) ? ridden : null;
                if (seat != null && seat.Turns.TryGetComponent(out Draggable seatPiece) && !Contains(_spot.Furniture, seatPiece))
                {
                    vehicles ??= new List<Draggable>();
                    if (!vehicles.Contains(seatPiece))
                    {
                        vehicles.Add(seatPiece);
                    }
                }

                if (person.GetComponentInChildren<Ragdoll>() is Ragdoll ragdoll && ragdoll != null)
                {
                    ragdoll.ServerApplyBlast(way * speed, knockdown: true);
                }

                if (seat != null && seat.Sitter == person.gameObject)
                {
                    seat.ServerRelease();
                }
            }

            foreach (BodyDraggable skeleton in _spot.Remains)
            {
                if (skeleton.TryGetComponent(out Ragdoll ragdoll))
                {
                    ragdoll.ServerApplyBlast(way * speed, knockdown: true);
                }
            }

            foreach (Draggable piece in _spot.Furniture)
            {
                FlingFurniture(piece, way, speed);
            }

            if (vehicles != null)
            {
                foreach (Draggable vehicle in vehicles)
                {
                    FlingFurniture(vehicle, way, speed);
                }
            }

            foreach (IFlingTarget creature in _spot.Flingables)
            {
                creature.ServerFling(way * (speed * Random.Range(1f - Spread, 1f + Spread)), FurnitureDecay);
            }

            DisposalEffects.Play(DisposalAudioTrackIds.Clang, transform.position);
            RpcFired();
            return true;
        }

        private void FlingFurniture(Draggable piece, Vector3 way, float speed)
        {
            if (piece.ServerFling(way * (speed * Random.Range(1f - Spread, 1f + Spread)), FurnitureDecay))
            {
                // Onto the driver's own line, or its corner catches the blast door's frame. After the throw, which measures it.
                piece.transform.position -= OffLine(piece.FootprintPosition);
            }
        }

        private static bool Contains(IReadOnlyList<Draggable> list, Draggable target)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == target)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Pulls crates off the end of the belt onto its middle, one at a time: the one on the plate keeps the next off it by
        /// its own size, and once that is thrown the next comes on.
        /// </summary>
        private void Gather()
        {
            foreach (Draggable piece in _spot.Furniture)
            {
                Vector3 way = transform.position - piece.FootprintPosition;
                way.y = 0f;
                if (way.sqrMagnitude > AtMiddle * AtMiddle)
                {
                    piece.ServerCarryAlong(Vector3.ClampMagnitude(way / LookSeconds, GatherSpeed), LookSeconds, GatherGrip);
                }
            }
        }

        /// <summary>How far to its side of the line it throws along.</summary>
        private Vector3 OffLine(Vector3 position) => Vector3.Project(position - transform.position, transform.right);

        [ObserversRpc(RunLocally = true)]
        private void RpcFired()
        {
            _firedAt = Time.time;
            _moving = true;
        }

        /// <summary>In physics steps, as a belt looks: between the frames of a slow server a heap would bounce off it and over the wall.</summary>
        private void FixedUpdate()
        {
            if (IsServerInitialized && Time.time >= _nextLook)
            {
                // What was thrown on by hand, or bounced off the shut door, joins the heap.
                _nextLook = Time.time + LookSeconds;
                _spot.Look(_plate);
                foreach (Item item in _spot.Items)
                {
                    BeltRide.ServerBegin(item);
                }

                _edge.ServerTick(transform, transform.position.y + Top);
            }
        }

        private void Update()
        {
            // Crates move in network ticks, after a frame's physics steps: gathered in those, one just thrown is pulled back first.
            if (IsServerInitialized && Time.time >= _nextGather)
            {
                _nextGather = Time.time + LookSeconds;
                _spot.Look(_plate);
                Gather();
            }

            if (!_moving || _pusher == null)
            {
                return;
            }

            float since = Time.time - _firedAt;
            float outBy = since < OutSeconds ? since / OutSeconds : 1f - ((since - OutSeconds) / BackSeconds);
            _moving = since < OutSeconds + BackSeconds;
            _pusher.localPosition = _pusherRest + new Vector3(0f, 0f, Stroke * Mathf.Clamp01(outBy));
        }
    }
}
