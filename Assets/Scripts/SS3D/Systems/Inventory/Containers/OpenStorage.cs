using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>Items lying in plain view in an open container (<see cref="IOpenStorage"/>), which a hand can take by clicking them.</summary>
    public static class OpenStorage
    {
        /// <summary>Whether the container's items lie in plain view now.</summary>
        public static bool IsOpen(AttachedContainer container) =>
            container != null && container.TryGetComponent(out IOpenStorage open) && open.ItemsInReach;

        /// <summary>The open container <paramref name="item"/> lies in, if any.</summary>
        public static bool TryGet(Item item, out AttachedContainer container)
        {
            container = item == null ? null : item.Container != null ? item.Container : item.LocalHolder;
            return IsOpen(container);
        }

        /// <summary>Whether <paramref name="taker"/> can take the item as it is: it lies loose, or in an open container it has access to.</summary>
        public static bool IsFreeToTake(Item item, Component taker) =>
            !item.IsInContainer()
            || (TryGet(item, out AttachedContainer container) && container.IsAccessibleBy(taker.GetComponentInParent<HumanInventory>()));

        /// <summary>
        /// What a hand can do with an item: pick it up, add it to the matching stack it holds, or drag it
        /// (<paramref name="drag"/>, null when it can't be). An item in an open container also stands for the container: what
        /// the hand holds goes in with it, for a full locker shows little else to click.
        /// </summary>
        public static IInteraction[] InteractionsOn(Item item, IInteraction drag)
        {
            IInteraction pickup = new PickupInteraction { Icon = null };
            IInteraction stack = new StackPickupInteraction();
            if (TryGet(item, out AttachedContainer container))
            {
                return new[] { pickup, stack, new StoreInteraction(container) };
            }

            return drag == null ? new[] { pickup, stack } : new[] { pickup, stack, drag };
        }
    }
}
