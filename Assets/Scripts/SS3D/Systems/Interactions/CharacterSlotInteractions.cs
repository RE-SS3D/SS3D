using System;
using FishNet.Object;
using SS3D.Interactions;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// What a click on a slot of another character's Search paperdoll starts (inventory-storage.md §9): a filled slot
    /// is a take into the empty active hand, an empty slot a put of the active hand's item. An item dropped on a slot is
    /// always a put, so it needs an empty one. Both take the same time: quick on the dead or unconscious, longer on an alert
    /// character, longest for a slot they can't see into.
    /// </summary>
    public static class CharacterSlotInteractions
    {
        public readonly struct Request
        {
            public Request(DelayedInteraction interaction, Item item, bool blind, bool isPut)
            {
                Interaction = interaction;
                Item = item;
                Blind = blind;
                IsPut = isPut;
            }

            public DelayedInteraction Interaction { get; }

            /// <summary>The item taken, or the one put on.</summary>
            public Item Item { get; }

            /// <summary>A pocket or suit storage on an alert character: slower, and they are warned differently.</summary>
            public bool Blind { get; }

            public bool IsPut { get; }
        }

        /// <summary>
        /// Server: what <paramref name="taker"/>'s client asked for, a click on a slot or a drop on it, with everything it sent
        /// checked. The request's own reach and storage checks are left to its <c>CanInteract</c>.
        /// </summary>
        /// <param name="isDrop">An item was dropped on the slot; <paramref name="droppedObject"/> is null if it is gone since.</param>
        public static bool TryCreateRequested(
            Component taker,
            NetworkObject victimObject,
            byte slotByte,
            bool isDrop,
            NetworkObject droppedObject,
            out Hand hand,
            out HumanInventory victim,
            out Request request)
        {
            request = default;
            victim = victimObject != null ? victimObject.GetComponentInChildren<HumanInventory>() : null;
            hand = taker.TryGetComponent(out Hands hands) ? hands.SelectedHand : null;
            if (hand == null || !Enum.IsDefined(typeof(CharacterExamineSlot), (int)slotByte)
                || !CharacterLootUtility.IsOtherCharacter(taker.GetComponentInChildren<HumanInventory>(), victim))
            {
                return false;
            }

            CharacterExamineSlot slot = (CharacterExamineSlot)slotByte;
            return isDrop
                ? droppedObject != null && droppedObject.TryGetComponent(out Item dropped) && TryCreatePut(victim, slot, dropped, out request)
                : TryCreate(hand, victim, slot, out request);
        }

        /// <summary>Whether <paramref name="item"/> dropped on that slot would be put on <paramref name="victim"/>, as far as this peer sees.</summary>
        public static bool TakesDrop(HumanInventory victim, CharacterExamineSlot slot, Item item) =>
            PutOnCharacterInteraction.TryGetTarget(victim, slot, item, out _, out _) && !SuitBoundItem.IsBound(item);

        public static bool TryCreate(Hand hand, HumanInventory victim, CharacterExamineSlot slot, out Request request)
        {
            if (CharacterExamineContentBuilder.TryGetItemInSlot(victim, slot, out Item worn))
            {
                float seconds = Seconds(victim, slot, out bool blind);
                request = new Request(new TakeFromCharacterInteraction(victim, slot, worn, seconds), worn, blind, isPut: false);
                return true;
            }

            return TryCreatePut(victim, slot, hand.ItemInHand, out request);
        }

        private static bool TryCreatePut(HumanInventory victim, CharacterExamineSlot slot, Item item, out Request request)
        {
            request = default;
            if (item == null || !PutOnCharacterInteraction.TryGetTarget(victim, slot, item, out _, out _))
            {
                return false;
            }

            float seconds = Seconds(victim, slot, out bool blind);
            request = new Request(new PutOnCharacterInteraction(victim, slot, item, seconds), item, blind, isPut: true);
            return true;
        }

        private static float Seconds(HumanInventory victim, CharacterExamineSlot slot, out bool blind)
        {
            bool incapacitated = CharacterLootUtility.IsLootable(victim);
            blind = !incapacitated && CharacterExamineContentBuilder.IsHiddenWhileAlert(slot);
            return CharacterLootUtility.TakeSeconds(incapacitated, blind);
        }
    }
}
