using FishNet;
using SS3D.Data.Persistence;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Puts several new items of one kind into a container at once (the map editor filling a locker). An amount counts whole
    /// items as the prefab spawns them, so one steel sheet is its stack of ten; stacks top up the ones already there first.
    /// </summary>
    public static class ContainerFill
    {
        /// <summary>How many units one new item is: its starting stack, or 1 for an item that doesn't stack.</summary>
        public static int UnitsEach(Item prefab) =>
            prefab.IsStackable ? ItemStackRules.ClampCount(prefab.InitialStackCount, prefab.MaxStackSize) : 1;

        /// <summary>How many more of <paramref name="prefab"/> the container takes: 0 when it is full or the item doesn't fit in it.</summary>
        public static int Room(AttachedContainer container, Item prefab)
        {
            if (container == null || prefab == null || !container.CanContainItem(prefab))
            {
                return 0;
            }

            int free = FreeSlots(container);
            if (!prefab.IsStackable)
            {
                return free;
            }

            int each = UnitsEach(prefab);
            int room = free * (prefab.MaxStackSize / each);
            foreach (Item stored in container.Items)
            {
                room += RoomOn(stored, prefab, each);
            }

            return room;
        }

        public static int FreeSlots(AttachedContainer container) =>
            Mathf.Max(0, (container.Size.x * container.Size.y) - container.ItemCount);

        /// <summary>Server: adds up to <paramref name="amount"/> new items, as many as fit, and returns how many that was.</summary>
        /// <param name="setup">What each carries (a filled bag's contents); null for the item's default.</param>
        public static int Add(AttachedContainer container, Item prefab, int amount, SavedSetupEntry[] setup = null)
        {
            int wanted = Mathf.Min(amount, Room(container, prefab));
            int left = wanted;
            if (left <= 0)
            {
                return 0;
            }

            int each = UnitsEach(prefab);
            if (prefab.IsStackable)
            {
                foreach (Item stored in container.Items)
                {
                    int onto = Mathf.Min(left, RoomOn(stored, prefab, each));
                    if (onto > 0)
                    {
                        stored.SetStackCount(stored.StackCount + (onto * each));
                        left -= onto;
                    }
                }
            }

            while (left > 0)
            {
                int together = prefab.IsStackable ? Mathf.Min(left, prefab.MaxStackSize / each) : 1;
                if (!TryAddOne(container, prefab, together * each, setup))
                {
                    break;
                }

                left -= together;
            }

            return wanted - left;
        }

        private static int RoomOn(Item stored, Item prefab, int each) =>
            stored != null && stored.CanMergeWith(prefab) ? Mathf.Max(0, prefab.MaxStackSize - stored.StackCount) / each : 0;

        private static bool TryAddOne(AttachedContainer container, Item prefab, int units, SavedSetupEntry[] setup)
        {
            Item item = Object.Instantiate(prefab, container.transform.position, Quaternion.identity);
            InstanceFinder.ServerManager.Spawn(item.GameObject);
            if (item.IsStackable)
            {
                item.SetStackCount(units);
            }

            ObjectSetup.Restore(item.GameObject, setup, prefab.name);
            if (container.AddItem(item))
            {
                return true;
            }

            ContainerContentsSetup.DespawnWithContents(item);
            return false;
        }
    }
}
