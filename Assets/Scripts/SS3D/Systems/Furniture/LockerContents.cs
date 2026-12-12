using System;
using System.Collections.Generic;
using System.Diagnostics;
using Coimbra;
using FishNet.Object;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// What an open locker shows: its items in a heap (<see cref="LockerPile"/>). One put in drops on from the top and jolts
    /// the rest, one taken out lets the rest slump, and any of them can be clicked (<see cref="IOpenStorage"/>). Behind a
    /// shut door nothing shows and nothing runs. Sits on the locker's storage, beside its <see cref="AttachedContainer"/>.
    /// <para>
    /// Every peer builds its own heap from the replicated contents, so two players may see the same items lying
    /// differently. Each item hangs from a pivot of its own, which carries its place and any shrinking; the item's own scale
    /// never changes.
    /// </para>
    /// </summary>
    [RequireComponent(typeof(AttachedContainer))]
    public sealed class LockerContents : MonoBehaviour, IOpenStorage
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
        /// How much of a frame all the lockers that just opened may spend together on working out their heaps. A packed one
        /// needs tens of milliseconds in all, so it takes a few frames while the door swings, rather than one long one, and
        /// the next waits for it. An item is added whole, so one with an intricate shape can take a frame some way past this.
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

        // Opened, and the heap is still being worked out: these are not in it yet, and nothing shows until all of it lies still.
        private readonly List<Item> _waiting = new();
        private bool _preparing;
        private bool _appeared;

        private readonly LockerRegrowth _regrowth = new();
        private AttachedContainer _container;
        private LockerDoor _door;
        private LockerPile _pile;
        private bool _showing;
        private int _appearedOn = -1;
        private float _crowding = 1f;

        /// <inheritdoc />
        public bool ItemsInReach { get; private set; }

        /// <summary>The items the heap shows now.</summary>
        public int ShownCount => _slots.Count;

        /// <summary>Something in the heap still moves, or it isn't there yet.</summary>
        public bool IsMoving => _preparing || (_pile != null && _pile.IsAwake);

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
            _container.OnItemAttached += HandleItemAttached;
            _container.OnItemDetached += HandleItemDetached;
            _container.OnContentsChanged += HandleContentsChanged;
            if (_door != null)
            {
                _door.Shut += Hide;
            }

            enabled = false;
        }

        private void OnDestroy()
        {
            if (_container != null)
            {
                _container.OnItemAttached -= HandleItemAttached;
                _container.OnItemDetached -= HandleItemDetached;
                _container.OnContentsChanged -= HandleContentsChanged;
            }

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

            if (_showing)
            {
                return;
            }

            _showing = true;
            _preparing = true;
            _appeared = instantly;
            foreach (Item item in _container.Items)
            {
                if (item != null && item.LocalHolder == _container)
                {
                    _waiting.Add(item);
                }
            }

            Prepare();
        }

        /// <summary>Works on the heap of a locker that just opened for a part of this frame, and shows it once it lies still.</summary>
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
            if (ready)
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
                if (item != null && item.LocalHolder == _container)
                {
                    // Its own look only while the heap takes its shape: it has no place to be seen in yet.
                    item.SetVisibility(true);
                    AddToPile(item);
                    item.SetVisibility(false);
                }
            }

            return _pile == null || _pile.Settle(clock, PrepareMillisecondsPerFrame);
        }

        private void ShowAll()
        {
            _preparing = false;
            foreach (Item item in _container.Items)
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

        private void HandleItemAttached(object sender, Item item)
        {
            if (!_showing || item == null || Find(item) != null)
            {
                return;
            }

            if (_preparing)
            {
                _waiting.Add(item);
                return;
            }

            bool fromHand = ItemStorageHistory.TryGetPlaceBefore(item, out Pose before) && CameFromOutside(before.position);
            // First its own look back (a garment's folded form), for the pile takes its shape from it.
            item.SetVisibility(true);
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

        private void HandleItemDetached(object sender, Item item)
        {
            Slot slot = Find(item);
            if (slot == null)
            {
                _waiting.Remove(item);
                _pile?.Remove(item);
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

        /// <summary>Clears out what left without saying so: items destroyed where they lay, and a container emptied at once.</summary>
        private void HandleContentsChanged(AttachedContainer container, Item oldItem, Item newItem, ContainerChangeType type)
        {
            if (type != ContainerChangeType.Remove || _pile == null)
            {
                return;
            }

            for (int i = _slots.Count - 1; i >= 0; i--)
            {
                if (_slots[i].Item == null || !container.FindItem(_slots[i].Item, out int _))
                {
                    Release(_slots[i]);
                }
            }

            _pile.RemoveWhere(item => item == null || !container.FindItem(item, out int _));
            enabled = true;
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
            StoredItemPlacement.Display(item, pivot);

            Slot slot = new() { Item = item, Pivot = pivot, Scale = 1f, FromScale = 1f };
            _slots.Add(slot);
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
            bool held = StoredItemPlacement.LetGo(slot.Item, slot.Pivot);
            if (slot.Pivot != null)
            {
                slot.Pivot.gameObject.Dispose(true);
            }

            return held;
        }

        /// <summary>The door is shut: the items go back to being stored out of sight, and the heap is let go.</summary>
        private void Hide()
        {
            if (!_showing)
            {
                return;
            }

            _showing = false;
            _preparing = false;
            _waiting.Clear();
            for (int i = _slots.Count - 1; i >= 0; i--)
            {
                Slot slot = _slots[i];
                Item item = slot.Item;
                if (Release(slot))
                {
                    StoredItemPlacement.PutAway(_container, item);
                    item.ApplyRestScale();
                }
            }

            DropPile();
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
            if (_door != null)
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
