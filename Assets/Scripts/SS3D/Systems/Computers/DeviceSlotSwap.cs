using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Computers
{
    /// <summary>Server moves between a device's slot and a body: the swap, and an item handed back.</summary>
    public static class DeviceSlotSwap
    {
        /// <summary>
        /// Puts <paramref name="incoming"/> in <paramref name="slot"/> in place of <paramref name="old"/>, which goes where the
        /// new one came from, or to <paramref name="hand"/> when it doesn't fit there. Nothing moves when it can't be done.
        /// </summary>
        public static bool TrySwap(AttachedContainer slot, Item old, Item incoming, Hand hand)
        {
            AttachedContainer from = incoming.Container;
            if (from == null || !from.CanRemoveItem(incoming) || !slot.CanRemoveItem(old))
            {
                return false;
            }

            Vector2Int place = from.PositionOf(incoming);
            Vector2Int seat = slot.PositionOf(old);
            slot.RemoveItem(old);
            if (!from.TransferItemToOther(incoming, seat, slot))
            {
                slot.AddItemPosition(old, seat);
                return false;
            }

            bool returned = from.Type != ContainerType.Hand && from.CanContainItemAtPosition(old, place) && from.AddItemPosition(old, place);
            if (!returned)
            {
                GiveTo(old, hand);
            }

            return true;
        }

        /// <summary><paramref name="item"/> into <paramref name="hand"/>, else the body's other hand, else onto the floor where it is.</summary>
        public static void GiveTo(Item item, Hand hand)
        {
            if (SingleSlotOps.TakeInto(item, hand))
            {
                return;
            }

            Hands hands = hand != null ? hand.GetComponentInParent<Hands>() : null;
            if (hands != null)
            {
                foreach (Hand other in hands.PlayerHands)
                {
                    if (other != hand && SingleSlotOps.TakeInto(item, other))
                    {
                        return;
                    }
                }
            }

            ItemLifecycle.ServerReleaseInPlace(item);
        }
    }
}
