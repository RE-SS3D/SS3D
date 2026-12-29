using System.Collections.Generic;
using System.Runtime.CompilerServices;
using FishNet.Connection;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Systems.Assembly;
using SS3D.Systems.Combat;
using SS3D.Systems.IngameConsoleSystem;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

[assembly: InternalsVisibleTo("SS3D.Tests.EditMode")]

namespace SS3D.UI.MachineInterface
{
    /// <summary>How a press on Take ended (<see cref="VendingTray.Take"/>).</summary>
    internal enum TrayTake
    {
        Taken,

        /// <summary>The taker has no free hand for it, or a wall, window or closed door is in the way.</summary>
        NoFreeHand,

        /// <summary>Somebody else has had it, or it is too far off.</summary>
        Gone,
    }

    /// <summary>
    /// Server: what a vending machine has sold and nobody has taken yet, as its screen lists it. The goods wait inside until
    /// someone takes them, or, at a machine that throws them out, already lie before it: those leave the list for good once
    /// somebody has picked them up, wherever they are put down after, or they are too far off. Whoever reaches the machine can
    /// take anything on the list, on purpose also goods that rolled out of arm's reach, but not past a wall, window or closed door.
    /// </summary>
    internal sealed class VendingTray
    {
        /// <summary>Thrown goods farther from the slot than this are off the list, metres.</summary>
        private const float ListedWithin = 3f;

        private readonly struct Entry
        {
            public Entry(int id, int productIndex, string name, bool isThrown, Item item)
            {
                Id = id;
                ProductIndex = productIndex;
                Name = name;
                IsThrown = isThrown;
                Item = item;
            }

            /// <summary>Its own for good: its place on the list shifts as others come and go.</summary>
            public int Id { get; }

            public int ProductIndex { get; }

            public string Name { get; }

            /// <summary>It is out of the machine already, as <see cref="Item"/>.</summary>
            public bool IsThrown { get; }

            public Item Item { get; }
        }

        private readonly List<Entry> _entries = new();
        private readonly VendingMachineController _vendor;
        private readonly Transform _slot;

        private int _lastId;

        public VendingTray(VendingMachineController vendor, Transform slot)
        {
            _vendor = vendor;
            _slot = slot;
        }

        public int Count => _entries.Count;

        /// <summary>Every place holds goods that wait inside, so there is no room for more. Those on the floor give up theirs.</summary>
        public bool IsFull => _entries.Count >= VendingInterfaceSnapshot.MaxTrayItems && !_entries.Exists(entry => entry.IsThrown);

        public int IdAt(int index) => _entries[index].Id;

        public string NameAt(int index) => _entries[index].Name;

        public int ProductAt(int index) => _entries[index].ProductIndex;

        /// <summary>Where the entry with this id is now. False once it is off the list.</summary>
        public bool TryFind(int id, out int index)
        {
            index = _entries.FindIndex(entry => entry.Id == id);
            return index >= 0;
        }

        /// <summary>One unit waits inside the machine.</summary>
        public void Add(int productIndex, string name)
        {
            MakeRoom();
            _entries.Add(new Entry(++_lastId, productIndex, name, false, null));
        }

        /// <summary>
        /// One unit lies before the machine as <paramref name="item"/>. It isn't listed if the tray is full of goods that wait inside:
        /// it can still be picked up.
        /// </summary>
        public void AddThrown(int productIndex, string name, Item item)
        {
            if (IsFull)
            {
                return;
            }

            MakeRoom();
            _entries.Add(new Entry(++_lastId, productIndex, name, true, item));
        }

        /// <summary>Takes the thrown goods off the list that are gone, have been held or are too far away.</summary>
        public void DropTaken() => _entries.RemoveAll(entry => entry.IsThrown && !IsLyingNear(entry.Item));

        /// <summary>
        /// Hands an entry to <paramref name="taker"/> and takes it off the list. Without a free hand, goods inside the machine are
        /// stood before it, and thrown ones stay where they lie and on the list.
        /// </summary>
        public TrayTake Take(int index, NetworkConnection taker)
        {
            Entry entry = _entries[index];
            TrayTake result = TrayTake.Taken;
            if (!entry.IsThrown)
            {
                HandOut(_vendor.ProductAt(entry.ProductIndex).PrefabAsset.Id, taker);
            }
            else if (!IsLyingNear(entry.Item))
            {
                result = TrayTake.Gone;
            }
            else if (!TryPickUp(entry.Item, taker))
            {
                return TrayTake.NoFreeHand;
            }

            _entries.RemoveAt(index);
            return result;
        }

        /// <summary>The goods that have lain on the floor the longest go off a list with no place left: they can still be picked up.</summary>
        private void MakeRoom()
        {
            if (_entries.Count >= VendingInterfaceSnapshot.MaxTrayItems && !IsFull)
            {
                _entries.RemoveAt(_entries.FindIndex(entry => entry.IsThrown));
            }
        }

        private bool TryPickUp(Item item, NetworkConnection taker)
        {
            if (!TryFreeHand(taker, item, item.transform.position, out Hand hand) || !IsOpenBetween(hand, item))
            {
                return false;
            }

            hand.Pickup(item);

            // It may have joined a stack the taker holds, and be gone.
            return !IsLyingNear(item);
        }

        /// <summary>
        /// Whether no wall, window or closed door stands between <paramref name="hand"/> and <paramref name="item"/>, however far off
        /// that lies. A hand's own range check stops asking past arm's reach.
        /// </summary>
        internal static bool IsOpenBetween(Hand hand, Item item) => RangeLimit.InReach(hand.ReachOrigin, hand,
            from => InteractionExtensions.IsReachUnobstructed(from, item.transform.position, item));

        private bool IsLyingNear(Item item) =>
            item != null && item.IsSpawned && !item.HasBeenHeld
            && Vector3.Distance(item.transform.position, _slot.position) <= ListedWithin;

        /// <summary>
        /// The hand of the taker's that takes <paramref name="item"/>, if the selected one is empty and reaches the machine or
        /// <paramref name="at"/>, with no wall between.
        /// </summary>
        private bool TryFreeHand(NetworkConnection taker, Item item, Vector3 at, out Hand target)
        {
            target = null;
            if (!MachineInterfaceOperatorResolver.TryResolveInventory(taker, out HumanInventory inventory) || inventory.Hands == null)
            {
                return false;
            }

            Hand hand = inventory.Hands.SelectedHand;
            return hand != null
                && hand.IsEmpty()
                && InteractionExtensions.RangeCheck(new InteractionEvent(hand, _vendor, at, Vector3.up))
                && TwoHandedWeaponRules.TryResolveHandForItem(inventory.Hands, item, hand, out target);
        }

        private void HandOut(string assetId, NetworkConnection taker)
        {
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            bool isKnown = CommandResolver.TryResolveItemAsset(assetId, out Item prefab, out _);
            if (isKnown && TryFreeHand(taker, prefab, _slot.position, out Hand hand)
                && items.SpawnItemInContainer(prefab.GameObject, hand.Container) != null)
            {
                return;
            }

            // Hands full or out of reach: it is stood before the slot, clear of what is there, so an open cup or bottle keeps its drink.
            float yaw = _slot.eulerAngles.y;
            items.SpawnItemAtRest(assetId, isKnown ? StandingSpot(prefab, yaw) : _slot.position, yaw);
        }

        /// <summary>The first free spot on the floor before the machine or beside it, or the slot when all of it is walled in.</summary>
        private Vector3 StandingSpot(Item prefab, float yaw)
        {
            Transform machine = _vendor.transform;
            Vector3 slot = _slot.position;
            Bounds size = DispenseSpot.AtRest(prefab, yaw);
            Vector3 front = machine.position + DispenseSpot.Outward(machine, slot);
            AssemblyDropSpots spots = AssemblyDropSpots.ForGoods(machine, front, DispenseSpot.HalfWidth(size));
            return spots.TryNext(out Vector3 ground) ? DispenseSpot.StandOn(ground, size) : slot;
        }
    }
}
