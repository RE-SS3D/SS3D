using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// /tg/'s push broom (cleaning.md §3). A click on the floor, or on something lying there, sweeps that tile on to the next.
    /// Use takes it in both hands; held so, what lies loose in front is pushed along ahead of the walking or running body. A
    /// disposal unit in the way takes what is swept into it. The server owns the grip and does the sweeping; everyone sees the
    /// body sweep as it mops (<see cref="MopStroke"/>).
    /// </summary>
    [RequireComponent(typeof(Item))]
    public sealed class PushBroom : InteractionTargetNetworkBehaviour, IToggleable, IInteractionSourceExtension, INotStoredByClick,
        IOccupiesBothHands, IStrokedTool
    {
        /// <summary>Under the pickup's, so a click on one lying about picks it up.</summary>
        private const int GripPriority = 20;

        /// <summary>How fast (m/s) a swept thing leaves, along the deck.</summary>
        private const float PushSpeed = 2.8f;

        /// <summary>
        /// The hop (m/s) it takes. It is in the air long enough to land about a tile on, however much it drags once down.
        /// </summary>
        private const float PushLift = 1.6f;

        /// <summary>Things further over or under the floor than this (m) are not being swept: on a table, or another deck.</summary>
        private const float SweepHeight = 0.6f;

        /// <summary>The hop (m/s) that gets a resting thing moving when the held broom first meets it.</summary>
        private const float Nudge = 0.5f;

        /// <summary>Share of the last step's speed the body's smoothed speed takes on each physics step.</summary>
        private const float Smoothing = 0.3f;

        /// <summary>How fast the speed a client sees the body walk at settles, per second: a jerky frame doesn't stop the stroke.</summary>
        private const float SeenRate = 20f;

        /// <summary>A step longer than this (m) is no walk: a teleport.</summary>
        private const float MostStep = 1f;

        /// <summary>Seconds between tries at a disposal unit that didn't take something.</summary>
        private const float UnitSeconds = 0.5f;

        private const float SoundVolume = 0.35f;

        /// <summary>Seconds a click's stroke lasts.</summary>
        private const float StrokeSeconds = 0.75f;

        [Tooltip("The broom's mesh, which leaves the hand's hold to follow the stroke.")]
        [SerializeField] private Transform _visual;

        [Tooltip("Where its head meets the floor and where its shaft ends, in the mesh's own space.")]
        [SerializeField] private Vector3 _head = new(0f, -0.7f, 0f);
        [SerializeField] private Vector3 _top = new(0f, 0.7f, 0f);

        [RoundScoped]
        private static readonly Collider[] Nearby = new Collider[128];

        private readonly SyncVar<bool> _braced = new();
        private readonly List<Item> _swept = new();

        private Item _item;
        private IInteraction[] _interactions;
        private Vector2Int _tile;
        private HashSet<Item> _pushed = new();
        private HashSet<Item> _pushedBefore = new();
        private Vector3 _lastFeet;
        private Vector3 _velocity;
        private float _nextUnitTime;
        private Vector3 _seenFeet;
        private float _seenSpeed;

        /// <summary>Both hands are on it, so walking sweeps.</summary>
        public bool Braced => _braced.Value;

        public bool OccupiesBothHands => _braced.Value;

        Transform IStrokedTool.Visual => _visual;

        Vector3 IStrokedTool.Head => _head;

        Vector3 IStrokedTool.Top => _top;

        float IStrokedTool.Seconds => StrokeSeconds;

        public bool GetState() => _braced.Value;

        protected override void OnAwake()
        {
            base.OnAwake();
            _item = GetComponent<Item>();
            _braced.OnChange += (_, _, _) => TwoHandedWeaponRules.NotifyReservationChanged();
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[]
            {
                new ToggleInteraction
                {
                    OnName = "Hold in one hand",
                    OffName = "Hold with both hands",
                    Priority = GripPriority,
                    RangeCheck = false,
                    CanInteractCallback = InteractionFacing.ActsOnHeldItem,
                },
            };

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            FloorClick.Add(new SweepInteraction(this), targets, interactions, context);
        }

        public void Toggle()
        {
            if (!IsServerInitialized || (!_braced.Value && !ServerTakeBothHands()))
            {
                return;
            }

            _braced.Value = !_braced.Value;
            if (_braced.Value && TryFindHolder(out Hands hands, out _))
            {
                _lastFeet = hands.transform.position;
                _velocity = Vector3.zero;
            }
        }

        // Every client: a body walking with it in both hands is seen sweeping.
        private void Update()
        {
            if (!IsClientInitialized || !_braced.Value || _visual == null || Time.deltaTime <= 0f || !TryFindHolder(out Hands hands, out Hand hand))
            {
                _seenSpeed = 0f;
                return;
            }

            Transform body = hands.transform;
            Vector3 step = Vector3.ProjectOnPlane(body.position - _seenFeet, Vector3.up);
            _seenFeet = body.position;
            float speed = step.magnitude > MostStep ? 0f : Vector3.Dot(step, body.forward) / Time.deltaTime;
            _seenSpeed = Mathf.Lerp(_seenSpeed, speed, 1f - Mathf.Exp(-SeenRate * Time.deltaTime));
            if (_seenSpeed >= PushBroomRules.LeastSpeed)
            {
                MopStroke.Follow(body.gameObject, this, hand.Side == HandSide.Left);
            }
        }

        [ObserversRpc]
        private void ObserversStroke(NetworkObject body, bool isLeft, Vector3 point)
        {
            if (body != null && _visual != null)
            {
                MopStroke.Begin(body.gameObject, this, isLeft, point);
            }
        }

        private void FixedUpdate()
        {
            if (!IsServerInitialized || !_braced.Value)
            {
                return;
            }

            // Out of the hand, it is no longer held with both.
            if (!TryFindHolder(out Hands hands, out _))
            {
                _braced.Value = false;
                ForgetPushed();
                return;
            }

            Transform body = hands.transform;
            Vector3 step = body.position - _lastFeet;
            _lastFeet = body.position;
            if (step.magnitude > MostStep)
            {
                _velocity = Vector3.zero;
                return;
            }

            _velocity = Vector3.Lerp(_velocity, step / Time.fixedDeltaTime, Smoothing);
            Vector3 forward = Vector3.ProjectOnPlane(body.forward, Vector3.up).normalized;
            ServerPush(body.position, forward, Vector3.Dot(_velocity, forward), BodyOf(hands));
        }

        /// <summary>Server: keeps the loose things in front of a walking body moving ahead of it, for this physics step.</summary>
        private void ServerPush(Vector3 feet, Vector3 forward, float speed, NetworkObject actor)
        {
            (_pushed, _pushedBefore) = (_pushedBefore, _pushed);
            _pushed.Clear();
            if (speed < PushBroomRules.LeastSpeed || forward == Vector3.zero)
            {
                return;
            }

            float reach = PushBroomRules.Reach(speed);
            float length = (reach + PushBroomRules.Behind) * 0.5f;
            Vector3 centre = feet + (forward * (length - PushBroomRules.Behind)) + (Vector3.up * (SweepHeight * 0.5f));
            Gather(centre, new Vector3(PushBroomRules.HalfWidth, SweepHeight * 0.5f, length), Quaternion.LookRotation(forward), null);
            if (_swept.Count == 0)
            {
                return;
            }

            DisposalUnit unit = Time.time < _nextUnitTime ? null : UnitAt(PushBroomRules.TileOf(feet + (forward * reach)), feet.y);
            if (unit != null)
            {
                _nextUnitTime = Time.time + UnitSeconds;
            }

            foreach (Item item in _swept)
            {
                float pushSpeed = PushBroomRules.PushSpeed(Vector3.Dot(item.transform.position - feet, forward), speed);
                if ((unit != null && unit.ServerTryInsert(item, actor)) || pushSpeed <= 0f || !item.TryGetComponent(out Rigidbody rigid))
                {
                    continue;
                }

                // Its own fall is kept, so it drops off a ledge and never climbs a wall it is pushed against.
                float lift = _pushedBefore.Contains(item) ? rigid.linearVelocity.y : Nudge;
                if (item.ServerLaunch((forward * pushSpeed) + (Vector3.up * lift), Vector3.zero))
                {
                    _pushed.Add(item);
                }
            }

            Vector2Int tile = PushBroomRules.TileOf(feet);
            if (tile != _tile && _pushed.Count > 0)
            {
                _tile = tile;
                PlaySweep(feet);
            }
        }

        private void ForgetPushed()
        {
            _pushed.Clear();
            _pushedBefore.Clear();
            _swept.Clear();
        }

        /// <summary>
        /// Server: pushes the loose things on <paramref name="tile"/> one tile along <paramref name="step"/>, into a
        /// disposal unit if one stands there. How many moved.
        /// </summary>
        public int ServerSweep(Vector2Int tile, Vector2Int step, float floorY, NetworkObject actor)
        {
            if (!IsServerInitialized || step == Vector2Int.zero)
            {
                return 0;
            }

            Gather(new Vector3(tile.x, floorY + (SweepHeight * 0.5f), tile.y), new Vector3(0.5f, SweepHeight * 0.5f, 0.5f), Quaternion.identity, tile);
            if (_swept.Count == 0)
            {
                return 0;
            }

            DisposalUnit unit = UnitAt(tile + step, floorY);
            Vector3 velocity = (new Vector3(step.x, 0f, step.y).normalized * PushSpeed) + (Vector3.up * PushLift);
            int moved = 0;
            foreach (Item item in _swept)
            {
                if ((unit != null && unit.ServerTryInsert(item, actor)) || item.ServerLaunch(velocity, Vector3.zero))
                {
                    moved++;
                }
            }

            if (moved > 0)
            {
                PlaySweep(new Vector3(tile.x, floorY, tile.y));
            }

            return moved;
        }

        private static void PlaySweep(Vector3 at)
        {
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, HealthAudioTrackIds.HelpUp, at, null, false, SoundVolume, 1.07f * SoundPitch.Vary(), 1f, 10f);
            }
        }

        /// <summary>
        /// The loose, unfixed items in the box, up to /tg/'s limit, and only those whose middle is on <paramref name="tile"/>
        /// when given one; the broom itself is in a hand.
        /// </summary>
        private void Gather(Vector3 centre, Vector3 halfSize, Quaternion turn, Vector2Int? tile)
        {
            _swept.Clear();
            int count = Physics.OverlapBoxNonAlloc(centre, halfSize, Nearby, turn, Physics.AllLayers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count && _swept.Count < PushBroomRules.Limit; i++)
            {
                Item item = Nearby[i].GetComponentInParent<Item>();
                if (item == null || item == _item || item.Container != null || item.Holder.Kind != HolderKind.None
                    || item.Anchored || item.Dragged || _swept.Contains(item)
                    || (tile.HasValue && PushBroomRules.TileOf(item.transform.position) != tile.Value))
                {
                    continue;
                }

                _swept.Add(item);
            }
        }

        private static DisposalUnit UnitAt(Vector2Int tile, float floorY)
        {
            Vector3 centre = new(tile.x, floorY + SweepHeight, tile.y);
            int count = Physics.OverlapBoxNonAlloc(centre, new Vector3(0.45f, SweepHeight, 0.45f), Nearby,
                Quaternion.identity, Physics.AllLayers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                DisposalUnit unit = Nearby[i].GetComponentInParent<DisposalUnit>();
                if (unit != null && PushBroomRules.TileOf(unit.transform.position) == tile)
                {
                    return unit;
                }
            }

            return null;
        }

        private static NetworkObject BodyOf(Hands hands)
        {
            Entity entity = hands.GetComponentInParent<Entity>();
            return entity != null ? entity.NetworkObject : null;
        }

        private bool TryFindHolder(out Hands hands, out Hand hand)
        {
            AttachedContainer container = _item.Container;
            hands = container != null ? container.GetComponentInParent<Hands>() : null;
            hand = TwoHandedWeaponRules.FindHandForContainer(hands, container);
            return hand != null;
        }

        /// <summary>The holder's other hand must be free; they're told if it isn't.</summary>
        private bool ServerTakeBothHands()
        {
            if (!TryFindHolder(out Hands hands, out Hand holding))
            {
                return false;
            }

            Hand other = TwoHandedWeaponRules.FindOtherHand(hands, holding);
            if (other == null || !other.IsEmpty() || CarryHands.IsTaken(other))
            {
                NetworkObject user = BodyOf(hands);
                if (user != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
                {
                    messages.Narrate(ActionMessageKeys.OtherHandBusy, null, user, NetworkObject, ActionVisibility.TargetOnly);
                }

                return false;
            }

            // The other hand can't be the active one while it is on the handle.
            hands.ServerSelectHand(holding);
            return true;
        }

        /// <summary>Scratch of the last query: dropped with the round, or it keeps a round's objects alive.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            System.Array.Clear(Nearby, 0, Nearby.Length);
            return 0;
        }

        private sealed class SweepInteraction : IToolInteraction
        {
            private readonly PushBroom _broom;

            public SweepInteraction(PushBroom broom) => _broom = broom;

            public int Priority => FloorClick.Priority;

            public string GetName(InteractionEvent interactionEvent) => "Sweep";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Clean;

            public bool CanInteract(InteractionEvent interactionEvent) =>
                _broom != null && FloorClick.TryGetSpot(interactionEvent, out _);

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (_broom == null || !FloorClick.TryGetSpot(interactionEvent, out Vector3 spot) || interactionEvent.Source.GetRootSource() is not Hand hand
                    || hand.GetComponentInParent<Hands>() is not { } hands)
                {
                    return false;
                }

                Vector3 at = interactionEvent.Target is Item clicked ? clicked.transform.position : spot;
                _broom.ServerSweep(PushBroomRules.TileOf(at), PushBroomRules.Step(at - hands.transform.position), spot.y, BodyOf(hands));
                _broom.ObserversStroke(BodyOf(hands), hand.Side == HandSide.Left, new Vector3(at.x, spot.y, at.z));
                return false;
            }
        }
    }
}
