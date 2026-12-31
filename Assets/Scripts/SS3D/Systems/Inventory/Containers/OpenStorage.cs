using System.Collections.Generic;
using SS3D.Interactions;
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
            container = HolderOf(item);
            return IsOpen(container);
        }

        /// <summary>Whether something holds the item: a hand, a slot, a bag, a locker. Its colliders are off while it does.</summary>
        public static bool IsStored(Item item) => HolderOf(item) != null;

        /// <summary>
        /// Whether a stored item can be seen where it is: what holds it shows what it holds (a hand, a slot that displays its
        /// item) or lies open, and so does whatever holds that. False for a loose item.
        /// </summary>
        public static bool IsStoredInPlainView(Item item)
        {
            AttachedContainer container = HolderOf(item);
            if (container == null)
            {
                return false;
            }

            while (container != null)
            {
                if (container.HideItems && !IsOpen(container))
                {
                    return false;
                }

                container = HolderOf(container.GetComponentInParent<Item>());
            }

            return true;
        }

        private static AttachedContainer HolderOf(Item item) =>
            item == null ? null : item.Container != null ? item.Container : item.AppliedHolder;

        /// <summary>Whether <paramref name="taker"/> can take the item as it is: it lies loose, or in an open container it has access to.</summary>
        public static bool IsFreeToTake(Item item, Component taker) =>
            !item.IsInContainer()
            || (TryGet(item, out AttachedContainer container) && container.IsAccessibleBy(taker.GetComponentInParent<HumanInventory>()));

        /// <summary>
        /// What a hand can do with an item: pick it up, add it to the matching stack it holds, take some of a stack, or drag it
        /// (<paramref name="drag"/>, null when it can't be). An item in an open container also stands for the container: what
        /// the hand holds goes in with it, for a full locker shows little else to click, or where it goes when that is full
        /// (<see cref="IOpenStorage.WhenFull"/>).
        /// </summary>
        public static IInteraction[] InteractionsOn(Item item, IInteraction drag, InteractionEvent interactionEvent)
        {
            List<IInteraction> verbs = new() { new PickupInteraction { Icon = null }, new StackPickupInteraction() };
            verbs.AddRange(SplitStackInteraction.For(item));
            if (TryGet(item, out AttachedContainer container))
            {
                verbs.Add(StoreInteraction.For(container, interactionEvent));
                if (container.TryGetComponent(out IOpenStorage open) && open.WhenFull is { } whenFull)
                {
                    verbs.Add(whenFull);
                }
            }
            else if (drag != null)
            {
                verbs.Add(drag);
            }

            return verbs.ToArray();
        }
    }
}
