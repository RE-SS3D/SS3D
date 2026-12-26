using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Server moves between a hand and a machine's one-item slot, shared by every single-slot machine: the APC's and the
    /// charger's power cell, the reagent dispenser's vessel.
    /// </summary>
    public static class SingleSlotOps
    {
        /// <summary>The <typeparamref name="T"/> on an item in <paramref name="slot"/>, skipping <paramref name="leaving"/>; or null.</summary>
        public static T ItemIn<T>(AttachedContainer slot, Item leaving = null)
            where T : Component
        {
            if (slot == null)
            {
                return null;
            }

            foreach (Item item in slot.Items)
            {
                if (item != null && item != leaving && item.TryGetComponent(out T found))
                {
                    return found;
                }
            }

            return null;
        }

        /// <summary>Moves <paramref name="item"/> out of whatever holds it (a hand) into <paramref name="slot"/>.</summary>
        public static bool Insert(AttachedContainer slot, Item item)
        {
            AttachedContainer from = item != null ? item.Container : null;
            if (slot == null || from == null || !slot.TryFindPositionFor(item, out Vector2Int position))
            {
                return false;
            }

            return from.TransferItemToOther(item, position, slot);
        }

        /// <summary>Moves the item <paramref name="held"/> sits on out of its slot into <paramref name="hand"/>, which must be empty.</summary>
        public static bool TakeInto(Component held, Hand hand)
        {
            if (held == null || hand == null || !hand.IsEmpty() || !held.TryGetComponent(out Item item))
            {
                return false;
            }

            hand.Pickup(item);
            return hand.Container != null && hand.Container.ContainsItem(item);
        }

        /// <summary>An empty hand of the body whose hand <paramref name="acting"/> is, for what a tool in that hand takes out; or null.</summary>
        public static Hand FreeHandBeside(Hand acting)
        {
            Hands hands = acting != null ? acting.GetComponentInParent<Hands>() : null;
            if (hands == null)
            {
                return null;
            }

            foreach (Hand hand in hands.PlayerHands)
            {
                if (hand != null && hand.IsEmpty() && hand.CanUseHand)
                {
                    return hand;
                }
            }

            return null;
        }
    }
}
