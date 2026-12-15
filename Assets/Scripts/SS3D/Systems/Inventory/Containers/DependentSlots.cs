using System.Collections.Generic;
using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Worn items that hang on another garment fall off when it comes off, as in /tg/station: a jumpsuit's belt,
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
                AttachedContainer container = item.Container;
                if (container == null)
                {
                    continue;
                }

                item.GiveOwnership(null);
                container.RemoveItem(item);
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
