using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Worn items that hang on another garment fall off when it comes off, as in /tg/station: a jumpsuit's belt and pockets,
    /// a suit's tank. A slot's <see cref="IStorageCondition.CanStore"/> says what it accepts; whatever a slot no
    /// longer accepts after a removal is dropped at the wearer's feet. Taking the garment off is never refused,
    /// by its wearer or by someone stripping them (inventory-storage.md §3).
    /// </summary>
    public static class DependentSlots
    {
        /// <summary>Drops every item on <paramref name="inventory"/> whose slot would no longer take it.</summary>
        public static void ServerDropUnsupported(HumanInventory inventory)
        {
            List<Item> fallen = null;
            foreach (AttachedContainer container in inventory.Containers)
            {
                if (container == null || container.Empty)
                {
                    continue;
                }

                IStorageCondition[] conditions = container.GetComponents<IStorageCondition>();
                if (conditions.Length == 0)
                {
                    continue;
                }

                foreach (Item item in container.Items)
                {
                    if (item != null && !SuitBoundItem.IsBound(item) && !AllowsStoring(conditions, container, item))
                    {
                        (fallen ??= new List<Item>()).Add(item);
                    }
                }
            }

            if (fallen == null)
            {
                return;
            }

            // Removing outside the loop over the containers' live item lists (inventory.md pitfall).
            foreach (Item item in fallen)
            {
                if (item.Container == null)
                {
                    continue;
                }

                item.GiveOwnership(null);
                ItemLifecycle.ServerReleaseInPlace(item);
            }
        }

        /// <summary>
        /// Before a garment is swapped for another: what hangs on it, for <see cref="ServerPutBack"/> once the new one is on.
        /// </summary>
        public static List<(AttachedContainer Slot, Item Item)> Hanging(HumanInventory inventory) =>
            inventory.Containers
                .Where(container => container != null && container.TryGetComponent(out IStorageCondition _))
                .SelectMany(slot => slot.Items.Select(item => (slot, item)))
                .ToList();

        /// <summary>
        /// Server: puts back what fell off during a swap. What was deleted, or went elsewhere, stays so, and what the slot no
        /// longer takes stays on the floor.
        /// </summary>
        public static void ServerPutBack(List<(AttachedContainer Slot, Item Item)> hanging)
        {
            foreach ((AttachedContainer slot, Item item) in hanging)
            {
                if (item != null && !item.Deleting && item.Container == null)
                {
                    slot.AddItem(item);
                }
            }
        }

        private static bool AllowsStoring(IStorageCondition[] conditions, AttachedContainer container, Item item)
        {
            foreach (IStorageCondition condition in conditions)
            {
                if (!condition.CanStore(container, item))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
