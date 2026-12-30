using SS3D.Systems.Tile;
using System;
using System.Collections.Generic;
using FishNet;
using FishNet.Component.Animating;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Furniture.TrashRoom;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Where a disposal run comes out (design disposal.md §5, /tg/ <c>outlet.dm</c>): it buzzes, and throws what arrived a
    /// couple of seconds later, as far as a multitool set it. In front of a conveyor belt it lays everything on that instead,
    /// however far it is set to throw, so nothing misses it.
    /// </summary>
    public class DisposalOutlet : NetworkActor, IDisposalElement, IInteractionTarget, IEditableSetup, IExamineContentProvider,
        IEmaggable, IBeltFeeder
    {
        /// <summary>/tg/'s settings, turtle, bumblebee and bullet: tiles thrown.</summary>
        private const int NearThrow = 2;

        private const int FarThrow = 6;

        private const int ThrowStep = 2;

        /// <summary>/tg/ <c>EJECT_RANGE_YEET</c>, an emagged outlet's.</summary>
        private const int EmaggedThrow = 10;

        private const float ThrowAfterSeconds = 2f;

        /// <summary>Arrivals closer together than this share one buzz and one hiss.</summary>
        private const float BuzzEverySeconds = 3f;

        /// <summary>How far in front of the outlet's middle things come out, m.</summary>
        private const float MouthDistance = 0.85f;

        /// <summary>So a crate doesn't come out into the person before it.</summary>
        private const float BigEverySeconds = 0.6f;

        /// <summary>A crate waits inside until the last one is this far along the belt, metres.</summary>
        private const float CrateRoom = 1.05f;

        /// <summary>But no longer than this, whatever is in the way: there may be somebody in it.</summary>
        private const float CrateWaitSeconds = 10f;

        /// <summary>/tg/ <c>use_tool(src, user, 20)</c>.</summary>
        private const float SliceSeconds = 2f;

        private static readonly int OpenStateHash = Animator.StringToHash("DisposalOutletOpen");

        [SerializeField]
        private NetworkAnimator _networkAnimator;

        private readonly List<Arrival> _arrivals = new();
        private readonly DisposalDoors _doors = DisposalDoors.OfOutlet();

        /// <summary>People, crates and lockers on their way onto a belt, which takes them one at a time.</summary>
        private readonly List<GameObject> _big = new();
        private float _nextBigAt;
        private float _buzzedAt = float.NegativeInfinity;
        private int _throwTiles = NearThrow;

        // Examine lines are written on each client.
        private readonly SyncVar<int> _syncedThrowTiles = new();

        public bool Emagged => ThrowTiles >= EmaggedThrow;

        /// <summary>Server: maximum ejection force, and it stays there.</summary>
        public bool ServerEmag()
        {
            if (Emagged)
            {
                return false;
            }

            SetThrowTiles(EmaggedThrow);
            return true;
        }

        public GameObject GameObject => this != null ? gameObject : null;

        /// <summary>How far arrivals are thrown, tiles.</summary>
        public int ThrowTiles => _syncedThrowTiles.Value > 0 ? _syncedThrowTiles.Value : _throwTiles;

        public override void OnStartServer()
        {
            base.OnStartServer();
            _syncedThrowTiles.Value = _throwTiles;
            ConveyorBelt.ServerFeederChanged(this);
        }

        public Vector3 FeedsAt => transform.position + transform.forward;

        private void Update()
        {
            if (!InstanceFinder.IsServerStarted)
            {
                return;
            }

            for (int i = _arrivals.Count - 1; i >= 0; i--)
            {
                Arrival arrival = _arrivals[i];
                if (Time.time < arrival.At)
                {
                    continue;
                }

                _arrivals.RemoveAt(i);
                Throw(arrival);
            }

            if (_big.Count > 0 && Time.time >= _nextBigAt)
            {
                // People don't wait for room.
                int person = _big.FindIndex(big => big == null || !big.TryGetComponent(out FurnitureParcel _));
                if (person >= 0 || Time.time >= _nextBigAt + CrateWaitSeconds || !HasBeltInFront(out int map) || HasRoomInFront(map))
                {
                    // They may have shut while it waited.
                    bool open = _doors.AreOpen;
                    PlayOpenAnimation();
                    if (open)
                    {
                        LetOutBig(Mathf.Max(person, 0));
                    }
                }
            }
        }

        /// <summary>Server: a flush's load has come down the pipes. <paramref name="air"/> may be null.</summary>
        public void OnFlushArrived(IReadOnlyList<Item> items, IReadOnlyList<GameObject> riders, DisposalAir air,
            IReadOnlyList<FurnitureParcel> freight = null)
        {
            foreach (FurnitureParcel furniture in freight ?? Array.Empty<FurnitureParcel>())
            {
                if (furniture != null)
                {
                    furniture.ServerCarry(transform.position);
                }
            }

            foreach (Item item in items)
            {
                if (item != null)
                {
                    item.transform.position = transform.position;
                }
            }

            PlayOpenAnimation();
            bool buzz = Time.time >= _buzzedAt + BuzzEverySeconds;
            if (buzz)
            {
                _buzzedAt = Time.time;
                DisposalEffects.Play(DisposalAudioTrackIds.OutletBuzz, transform.position);
            }

            _arrivals.Add(new Arrival(items, riders, air, buzz, Time.time + ThrowAfterSeconds, freight));
        }

        private void Throw(in Arrival arrival)
        {
            if (arrival.Hiss)
            {
                DisposalEffects.Play(DisposalAudioTrackIds.OutletHiss, transform.position);
            }

            if (!SubSystems.TryGet(out DisposalSubSystem disposal))
            {
                return;
            }

            bool belt = HasBeltInFront(out int map);
            if (belt)
            {
                if (_big.Count == 0)
                {
                    _nextBigAt = Mathf.Max(_nextBigAt, Time.time);
                }

                _big.AddRange(arrival.Riders);
                foreach (FurnitureParcel crate in arrival.Freight ?? Array.Empty<FurnitureParcel>())
                {
                    if (crate != null)
                    {
                        _big.Add(crate.gameObject);
                    }
                }
            }

            disposal.ServerLetOut(arrival.Items, belt ? Array.Empty<GameObject>() : arrival.Riders, arrival.Air, Mouth, GetFacingDirection(), belt ? NearThrow : _throwTiles,
                belt ? null : arrival.Freight, belt ? map : null);
        }

        private Vector3 Mouth => transform.position + (GetFacingDirection() * MouthDistance);

        private bool HasBeltInFront(out int map)
        {
            map = TileMaps.TileOf(transform).MapId;
            return ConveyorBelt.TryGetAt(Mouth, map, out ConveyorBelt _);
        }

        /// <summary>Whether no crate is on the tile in front, or still near it on the line. One parked beside the belt isn't in the way.</summary>
        private bool HasRoomInFront(int map)
        {
            Vector3 place = FeedsAt;
            foreach (Draggable piece in SceneRegistry<Draggable>.All)
            {
                Vector3 off = piece.FootprintPosition - place;
                off.y = 0f;
                if (off.sqrMagnitude < CrateRoom * CrateRoom && !(piece.TryGetComponent(out FurnitureParcel parcel) && parcel.Stowed)
                    && ConveyorBelt.TryGetAt(piece.FootprintPosition, map, out ConveyorBelt _))
                {
                    return false;
                }
            }

            return true;
        }

        private void LetOutBig(int index)
        {
            GameObject big = _big[index];
            _big.RemoveAt(index);
            _nextBigAt = Time.time + BigEverySeconds;
            if (big == null)
            {
                return;
            }

            if (big.TryGetComponent(out FurnitureParcel crate))
            {
                crate.ServerLetOut(FeedsAt, GetFacingDirection(), 0f);
            }
            else if (SubSystems.TryGet(out DisposalSubSystem disposal))
            {
                // Onto the belt in front, not past it.
                bool step = DeckSteps.TryGetTop(Mouth, out float top);
                Vector3 from = step ? new Vector3(Mouth.x, top, Mouth.z) : Mouth;
                disposal.ServerLetOut(Array.Empty<Item>(), new[] { big }, null, from, GetFacingDirection(), step ? 1f - MouthDistance : NearThrow);
            }
        }

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            new IInteraction[]
            {
                new DisposalOutletAdjustInteraction(this),
                new DisposalSliceInteraction(this, SliceSeconds, _ => true, ServerSlice),
            };

        /// <summary>Server: what is waiting to come out does so now, as the outlet is going (/tg/ <c>Destroy</c>).</summary>
        public override void OnStopServer()
        {
            base.OnStopServer();
            foreach (Arrival arrival in _arrivals)
            {
                Throw(arrival);
            }

            _arrivals.Clear();
            while (_big.Count > 0)
            {
                LetOutBig(0);
            }

            ConveyorBelt.ServerFeederChanged(this);
        }

        /// <summary>Server: the welder takes it off the floor as a piece still attached there (/tg/).</summary>
        private void ServerSlice(InteractionEvent interactionEvent)
        {
            if (!IsServerInitialized || !TryGetComponent(out PlacedTileObject placed) || !SubSystems.TryGet(out TileSubSystem tiles))
            {
                return;
            }

            var tile = new TileCoord(placed.MapId, placed.WorldOrigin);
            Direction facing = placed.Direction;
            if (tiles.Construction.On(tile.MapId).TryClearTile(tile.Centre, TileLayer.FurnitureBase, facing).Success)
            {
                DisposalConstruct.ServerSpawn(DisposalPiece.Outlet, facing, TileMaps.CentreOf(tile), anchored: true);
            }
        }

        /// <summary>Server: the next throw setting (/tg/ multitool_act).</summary>
        public void ServerCycleThrow()
        {
            if (!Emagged)
            {
                SetThrowTiles(_throwTiles >= FarThrow ? NearThrow : _throwTiles + ThrowStep);
            }
        }

        private void SetThrowTiles(int tiles)
        {
            _throwTiles = tiles;
            if (NetworkObject != null && NetworkObject.IsSpawned && IsServerInitialized)
            {
                _syncedThrowTiles.Value = tiles;
            }
        }

        private void PlayOpenAnimation()
        {
            if (!_doors.TryOpen(out float from))
            {
                return;
            }

            if (_networkAnimator == null)
            {
                _networkAnimator = GetComponent<NetworkAnimator>();
            }

            if (_networkAnimator != null)
            {
                _networkAnimator.Play(OpenStateHash, 0, from);
                return;
            }

            if (TryGetComponent(out Animator animator))
            {
                animator.Play(OpenStateHash, 0, from);
            }
        }

        private Vector3 GetFacingDirection()
        {
            // Tile objects are yaw-rotated to their Direction; flatten in case of slight pitch.
            Vector3 facing = transform.forward;
            facing.y = 0f;
            if (facing.sqrMagnitude < 0.0001f)
            {
                return Vector3.forward;
            }

            return facing.normalized;
        }

        void IExamineContentProvider.AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            (string key, string fallback) = Emagged ? (DisposalExamineKeys.ThrowEmagged, DisposalExamineKeys.ThrowEmaggedFallback)
                : ThrowTiles <= NearThrow
                    ? (DisposalExamineKeys.ThrowNear, DisposalExamineKeys.ThrowNearFallback)
                : ThrowTiles >= FarThrow ? (DisposalExamineKeys.ThrowFar, DisposalExamineKeys.ThrowFarFallback)
                : (DisposalExamineKeys.ThrowMiddle, DisposalExamineKeys.ThrowMiddleFallback);
            sections?.Add(new ExamineSection(ExamineText.Get(key, fallback)));
        }

        string IPersistentSetup.SetupKey => "disposal.outlet";

        string IEditableSetup.SetupTitle => "Disposal outlet";

        string IPersistentSetup.CaptureSetup() =>
            _throwTiles == NearThrow ? null : JsonUtility.ToJson(new OutletSetup { tiles = _throwTiles });

        void IPersistentSetup.RestoreSetup(string json) =>
            SetThrowTiles(string.IsNullOrEmpty(json) ? NearThrow : JsonUtility.FromJson<OutletSetup>(json).tiles);

        object IEditableSetup.DescribeSetup() => new OutletSetup { tiles = _throwTiles };

        bool IEditableSetup.ShowsSetupField(string field) => true;

        void IEditableSetup.ApplyEditedSetup(object setup) => SetThrowTiles(((OutletSetup)setup).tiles);

        private readonly struct Arrival
        {
            public readonly IReadOnlyList<Item> Items;
            public readonly IReadOnlyList<GameObject> Riders;
            public readonly DisposalAir Air;
            public readonly bool Hiss;
            public readonly float At;
            public readonly IReadOnlyList<FurnitureParcel> Freight;

            public Arrival(IReadOnlyList<Item> items, IReadOnlyList<GameObject> riders, DisposalAir air, bool hiss, float at,
                IReadOnlyList<FurnitureParcel> freight)
            {
                Freight = freight;
                Items = items;
                Riders = riders;
                Air = air;
                Hiss = hiss;
                At = at;
            }
        }

        [Serializable]
        private sealed class OutletSetup
        {
            [SetupField("Throw distance", Min = NearThrow, Max = FarThrow, Step = ThrowStep, Unit = "tiles")]
            public int tiles = NearThrow;
        }
    }
}
