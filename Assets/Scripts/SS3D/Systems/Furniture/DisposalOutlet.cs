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
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Where a disposal run comes out (design disposal.md §5, /tg/ <c>outlet.dm</c>): it buzzes, and throws what arrived a
    /// couple of seconds later, as far as a multitool set it.
    /// </summary>
    public class DisposalOutlet : NetworkActor, IDisposalElement, IInteractionTarget, IEditableSetup, IExamineContentProvider,
        IEmaggable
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

        /// <summary>/tg/ <c>use_tool(src, user, 20)</c>.</summary>
        private const float SliceSeconds = 2f;

        private static readonly int OpenStateHash = Animator.StringToHash("DisposalOutletOpen");

        [SerializeField]
        private NetworkAnimator _networkAnimator;

        private readonly List<Arrival> _arrivals = new();
        private readonly DisposalDoors _doors = new();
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
        }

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

            Vector3 way = GetFacingDirection();
            disposal.ServerLetOut(arrival.Items, arrival.Riders, arrival.Air, transform.position + (way * MouthDistance),
                way, _throwTiles, arrival.Freight);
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
