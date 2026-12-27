#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Coimbra;
using FishNet.Object;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// What an open locker shows: its items in a heap (<see cref="LockerPile"/>). One put in drops on from the top and jolts
    /// the rest, one taken out lets the rest slump, and any of them can be clicked (<see cref="IOpenStorage"/>). Behind a
    /// shut door nothing shows. Sits on the locker's storage, beside its <see cref="AttachedContainer"/>.
    /// <para>
    /// The heap is there before the door swings, so nothing pops in behind it: it is worked out while someone points at the
    /// shut locker (<see cref="WorkOutAhead"/>), it is kept as it lay when the door shuts, and a door opened on a heap that
    /// isn't ready waits for it (<see cref="LockerDoor.Hold"/>).
    /// </para>
    /// <para>
    /// Every peer builds its own heap from the replicated contents, so two players may see the same items lying
    /// differently. Each item hangs from a pivot of its own, which carries its place and any shrinking; the item's own scale
    /// never changes.
    /// </para>
    /// </summary>
    [RequireComponent(typeof(AttachedContainer))]
    public sealed class LockerContents : MonoBehaviour, IOpenStorage, IItemPresenter
    {
        /// <summary>The room the pile has, in the locker's axes: between its sides and back, from its floor to under its shelf, behind its door.</summary>
        public static readonly Bounds Inside = FromEdges(new Vector3(-0.235f, 0.075f, -0.185f), new Vector3(0.235f, 1.29f, 0.19f));

        private const string PivotName = "LockerPilePivot";
        private const float FlySeconds = 0.2f;
        private const float ShrinkSeconds = 0.15f;

        /// <summary>An item from further than this was not put in by hand: it just appears at the top, metres.</summary>
        private const float FarthestFlight = 2.5f;

        /// <summary>How far in front of the opening an item passes on its way in, so it comes through it and not the sides.</summary>
        private const float FlyInFront = 0.3f;

        private const float OpeningJolt = 0.35f;

        /// <summary>
        /// How much of a frame all lockers may spend together on working out their heaps. A packed one needs tens of
        /// milliseconds in all, so it takes a few frames rather than one long one, and the next waits for it. An item is added
        /// whole, so one with an intricate shape can take a frame some way past this.
        /// </summary>
        private const double PrepareMillisecondsPerFrame = 4d;
        private const float RockPerSpeed = 3.5f;

        private static readonly Stopwatch Preparing = new();
        private static int PreparingOn = -1;

        private sealed class Slot
        {
            public Item Item;
            public Transform Pivot;
            public Pose From;
            public float FromScale;
            public float Since;
            public float Seconds;
            public bool ThroughDoor;
            public float Scale;
        }

        private readonly List<Slot> _slots = new();

        // The heap is still being worked out: these are not in it yet, and nothing shows until all of it lies still.
        private readonly List<Item> _waiting = new();
        private bool _preparing;
        private bool _appeared;

        private readonly LockerRegrowth _regrowth = new();
        private AttachedContainer _container;
        private LockerDoor _door;
        private PutDownByLockerInteraction _whenFull;
        private LockerPile _pile;
        private bool _showing;
        private int _appearedOn = -1;
        private float _crowding = 1f;

        /// <inheritdoc />
        public bool ItemsInReach { get; private set; }

        /// <inheritdoc />
        public IInteraction WhenFull => _whenFull;

        /// <summary>The items the heap shows now.</summary>
        public int ShownCount => _slots.Count;

        /// <summary>Something in the heap still moves, or it isn't there yet.</summary>
        public bool IsMoving => _showing && (_preparing || (_pile != null && _pile.IsAwake));

        private static Bounds FromEdges(Vector3 min, Vector3 max)
        {
            Bounds bounds = default;
            bounds.SetMinMax(min, max);
            return bounds;
        }

        private void Awake()
        {
            _container = GetComponent<AttachedContainer>();
            _door = GetComponentInParent<LockerDoor>();
            _whenFull = new PutDownByLockerInteraction(GetComponentInParent<Locker>(), _container);
            _container.SetPresenter(this);
            if (_door != null)
            {
                _door.Shut += Hide;
            }

            enabled = false;
        }

        private void OnDestroy()
        {
            if (_door != null)
            {
                _door.Shut -= Hide;
            }

            DropPile();
            _regrowth.Finish();
        }

        /// <summary>
        /// The door opens or starts to shut. Opening shows the heap lying there already; it is hidden again once the door has
        /// closed on it (<see cref="LockerDoor.Shut"/>). <paramref name="instantly"/>: the locker appeared like this.
        /// </summary>
        public void SetOpen(bool open, bool instantly)
        {
            ItemsInReach = open;
            if (!open)
            {
                if (_door == null || _door.IsShut)
                {
                    Hide();
                }

                return;
            }

            if (instantly)
            {
                _appearedOn = Time.frameCount;
            }

            if (!_showing)
            {
                _showing = true;
                _appeared = instantly;
                TakeStock();
                Prepare();
            }

            // Also when it was shut and opened again before the heap was there.
            if (_preparing && !instantly && _door != null)
            {
                _door.Hold();
            }
        }

        /// <summary>
        /// Works out the heap behind the shut door, for whoever is about to open it. Asked again and again while they point at
        /// the locker, so it costs next to nothing once the heap is there.
        /// </summary>
        public void WorkOutAhead()
        {
            int inHeap = _pile != null && _pile.IsAlive ? _pile.Count : 0;
            if (_showing || _preparing || _container.AppliedItems.Count == inHeap)
            {
                return;
            }

            TakeStock();
            enabled = true;
        }

        /// <summary>Puts what the heap doesn't hold yet in line for it.</summary>
        private void TakeStock()
        {
            _preparing = true;
            if (_pile != null && !_pile.IsAlive)
            {
                DropPile();
            }

            foreach (Item item in _container.AppliedItems)
            {
                if (item != null && !_waiting.Contains(item) && (_pile == null || !_pile.TryGetPlace(item, out _, out _)))
                {
                    _waiting.Add(item);
                }
            }
        }

        /// <summary>Works on the heap for a part of this frame, and once it lies still shows it, if the locker is open.</summary>
        private void Prepare()
        {
            enabled = true;
            if (PreparingOn != Time.frameCount)
            {
                PreparingOn = Time.frameCount;
                Preparing.Reset();
            }

            Preparing.Start();
            bool ready = WorkOut(Preparing);
            Preparing.Stop();
            if (!ready)
            {
                return;
            }

            _preparing = false;
            if (_showing)
            {
                ShowAll();
            }
        }

        /// <summary>Piles up what still waits, until <paramref name="clock"/> passes the frame's share. True once the heap lies still.</summary>
        private bool WorkOut(Stopwatch clock)
        {
            while (_waiting.Count > 0)
            {
                if (clock.Elapsed.TotalMilliseconds >= PrepareMillisecondsPerFrame)
                {
                    return false;
                }

                Item item = _waiting[0];
                _waiting.RemoveAt(0);
                if (item != null && item.AppliedHolder == _container)
                {
                    // Its own look (a garment's folded form), for the heap takes its shape from it.
                    ItemPlacementApplier.ApplyWorldForm(item);
                    AddToPile(item);
                }
            }

            return _pile == null || _pile.Settle(clock, PrepareMillisecondsPerFrame);
        }

        private void ShowAll()
        {
            foreach (Item item in _container.AppliedItems.ToArray())
            {
                if (item != null && _pile != null && _pile.TryGetPlace(item, out _, out _))
                {
                    Show(item);
                }
            }

            if (!_appeared)
            {
                _pile?.Jolt(OpeningJolt);
            }

            Present();
            if (_door != null)
            {
                _door.LetGo();
            }
        }

        /// <summary>The item lying highest, the next to fall out.</summary>
        public Item Topmost()
        {
            Item top = null;
            float highest = float.NegativeInfinity;
            foreach (Slot slot in _slots)
            {
                if (slot.Item != null && slot.Pivot.localPosition.y > highest)
                {
                    highest = slot.Pivot.localPosition.y;
                    top = slot.Item;
                }
            }

            return top;
        }

        /// <summary>Shakes the heap: each item hops at up to <paramref name="speed"/> metres per second.</summary>
        public void Jolt(float speed)
        {
            if (_showing && _pile != null)
            {
                _pile.Jolt(speed);
                enabled = true;
            }
        }

        /// <inheritdoc />
        public bool Shows(Item item) => Find(item) != null;

        bool IItemPresenter.IsMoving(Item item) => IsMoving;

        /// <summary>Hung inside at the locker's own spot, out of sight; an open locker drops it on its heap.</summary>
        public void Present(Item item, AttachedContainer from)
        {
            ItemPlacementApplier.PlaceAtOffset(_container, item);
            if (item == null || Find(item) != null)
            {
                return;
            }

            if (_preparing)
            {
                _waiting.Add(item);
                return;
            }

            if (!_showing)
            {
                return;
            }

            bool fromHand = ItemStorageHistory.TryGetPlaceBefore(item, out Pose before) && CameFromOutside(before.position);
            // First its own look back (a garment's folded form), for the pile takes its shape from it.
            ItemPlacementApplier.ApplyWorldForm(item);
            AddToPile(item);
            Slot slot = Show(item);
            if (_appearedOn == Time.frameCount)
            {
                _pile.Settle();
            }
            else if (fromHand)
            {
                Fly(slot, new Pose(transform.InverseTransformPoint(before.position),
                    Quaternion.Inverse(transform.rotation) * before.rotation), FlySeconds, throughDoor: true);
            }

            Present();
        }

        /// <inheritdoc />
        public void Release(Item item, AttachedContainer to)
        {
            Slot slot = Find(item);
            if (slot == null)
            {
                _waiting.Remove(item);
                if (_showing || _preparing)
                {
                    _pile?.Remove(item);
                }
                else
                {
                    // Out of a kept heap, which nothing runs behind a shut door for the rest to slump: it is worked out afresh.
                    DropPile();
                }

                return;
            }

            // It was in plain view: whoever took it has it fly from here, not grow out of nothing.
            ItemStorageHistory.Forget(item);
            Release(slot);
            _pile.Remove(item);
            _regrowth.Add(item, slot.Scale);
            enabled = true;
        }

        /// <summary>It was near by, and not at the locker's own spot, where items made inside it appear.</summary>
        private bool CameFromOutside(Vector3 point)
        {
            Vector3 local = transform.InverseTransformPoint(point);
            bool overFloor = Mathf.Abs(local.x - Inside.center.x) < Inside.extents.x && Mathf.Abs(local.z - Inside.center.z) < Inside.extents.z;
            return !overFloor && local.sqrMagnitude < FarthestFlight * FarthestFlight;
        }

        private void AddToPile(Item item)
        {
            if (_pile == null || !_pile.IsAlive)
            {
                _pile = new LockerPile(Inside, Seed());
                _pile.Landed += HandleLanded;
                _crowding = 1f;
            }

            _pile.Add(item);
        }

        /// <summary>Shows an item of the heap, on a pivot of its own.</summary>
        private Slot Show(Item item)
        {
            Transform pivot = new GameObject(PivotName).transform;
            pivot.SetParent(transform, false);
            ItemStorageHistory.Forget(item);
            item.transform.SetParent(pivot, false);
            item.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);

            Slot slot = new() { Item = item, Pivot = pivot, Scale = 1f, FromScale = 1f };
            _slots.Add(slot);
            ItemPlacementApplier.Reapply(item);
            enabled = true;
            return slot;
        }

        /// <summary>The same on every peer, so their heaps start out alike; they can still come to lie differently.</summary>
        private int Seed()
        {
            NetworkObject locker = _container.NetworkObject;
            return locker != null ? locker.ObjectId : 0;
        }

        /// <summary>Takes the item off its pivot; false when it was no longer on it.</summary>
        private bool Release(Slot slot)
        {
            _slots.Remove(slot);
            bool held = ItemPlacementApplier.LetGo(slot.Item, slot.Pivot);
            if (slot.Pivot != null)
            {
                slot.Pivot.gameObject.Dispose(true);
            }

            return held;
        }

        /// <summary>The door is shut: the items go back to being stored out of sight, and the heap is kept as it lies.</summary>
        private void Hide()
        {
            if (!_showing)
            {
                return;
            }

            bool settled = !IsMoving;
            _showing = false;
            _preparing = false;
            _waiting.Clear();
            for (int i = _slots.Count - 1; i >= 0; i--)
            {
                Slot slot = _slots[i];
                Item item = slot.Item;
                if (Release(slot))
                {
                    ItemPlacementApplier.PlaceAtOffset(_container, item);
                    item.ApplyRestScale();
                    ItemPlacementApplier.Reapply(item);
                }
            }

            if (!settled)
            {
                DropPile();
            }

            enabled = _regrowth.IsBusy;
        }

        private void DropPile()
        {
            if (_pile == null)
            {
                return;
            }

            _pile.Landed -= HandleLanded;
            _pile.Dispose();
            _pile = null;
        }

        private Slot Find(Item item)
        {
            foreach (Slot slot in _slots)
            {
                if (ReferenceEquals(slot.Item, item))
                {
                    return slot;
                }
            }

            return null;
        }

        private void HandleLanded(float speed)
        {
            // Only what drops in on an open locker's heap is felt, not the heap being worked out.
            if (_door != null && !_preparing)
            {
                _door.Rock(new Vector2(speed, UnityEngine.Random.Range(-speed, speed)) * RockPerSpeed);
            }
        }

        private void LateUpdate()
        {
            if (_preparing)
            {
                _regrowth.Advance();
                Prepare();
                return;
            }

            if (!_showing)
            {
                _regrowth.Advance();
                enabled = _regrowth.IsBusy;
                return;
            }

            bool moving = _pile != null && _pile.Advance(Time.deltaTime);
            _regrowth.Advance();
            enabled = Present() || moving || _regrowth.IsBusy;
        }

        /// <summary>Puts every item where the heap has it. True while one is still on its way there.</summary>
        private bool Present()
        {
            if (_pile == null)
            {
                return false;
            }

            if (!Mathf.Approximately(_crowding, _pile.Crowding))
            {
                _crowding = _pile.Crowding;
                foreach (Slot slot in _slots)
                {
                    // Everything just shrank to make room, or grew back: it eases there.
                    if (slot.Seconds <= 0f && slot.Pivot.localPosition != Vector3.zero)
                    {
                        Fly(slot, new Pose(slot.Pivot.localPosition, slot.Pivot.localRotation), ShrinkSeconds, throughDoor: false);
                    }
                }
            }

            bool flying = false;
            foreach (Slot slot in _slots)
            {
                if (slot.Pivot == null || !_pile.TryGetPlace(slot.Item, out Pose place, out float scale))
                {
                    continue;
                }

                if (slot.Seconds > 0f)
                {
                    Blend(slot, ref place, ref scale);
                    flying |= slot.Seconds > 0f;
                }

                slot.Scale = scale;
                slot.Pivot.SetLocalPositionAndRotation(place.position, place.rotation);
                slot.Pivot.localScale = Vector3.one * scale;
            }

            return flying;
        }

        private static void Fly(Slot slot, Pose from, float seconds, bool throughDoor)
        {
            slot.From = from;
            slot.FromScale = slot.Scale;
            slot.Since = Time.time;
            slot.Seconds = seconds;
            slot.ThroughDoor = throughDoor;
        }

        private static void Blend(Slot slot, ref Pose place, ref float scale)
        {
            float t = (Time.time - slot.Since) / slot.Seconds;
            if (t >= 1f)
            {
                slot.Seconds = 0f;
                return;
            }

            float eased = Mathf.SmoothStep(0f, 1f, t);
            Vector3 at = Vector3.Lerp(slot.From.position, place.position, eased);
            if (slot.ThroughDoor)
            {
                // Bent past the front of the opening at the item's own height.
                Vector3 front = new(place.position.x, place.position.y, Inside.max.z + FlyInFront);
                at = Vector3.Lerp(Vector3.Lerp(slot.From.position, front, eased), Vector3.Lerp(front, place.position, eased), eased);
            }

            place = new Pose(at, Quaternion.Slerp(slot.From.rotation, place.rotation, eased));
            scale = Mathf.Lerp(slot.FromScale, scale, eased);
        }
    }
}
