using SS3D.Interactions;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// What a click on a slot of another character's Search paperdoll starts (inventory-storage.md §9): a filled slot
    /// is a take into the empty active hand, an empty slot a put of the active hand's item. Both take the same time:
    /// quick on the dead or unconscious, longer on an alert character, longest for a slot they can't see into.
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

        public static bool TryCreate(Hand hand, HumanInventory victim, CharacterExamineSlot slot, out Request request)
        {
            request = default;
            bool incapacitated = CharacterLootUtility.IsLootable(victim);
            bool blind = !incapacitated && CharacterExamineContentBuilder.IsHiddenWhileAlert(slot);
            float seconds = CharacterLootUtility.TakeSeconds(incapacitated, blind);

            if (CharacterExamineContentBuilder.TryGetItemInSlot(victim, slot, out Item worn))
            {
                request = new Request(new TakeFromCharacterInteraction(victim, slot, worn, seconds), worn, blind, isPut: false);
                return true;
            }

            Item held = hand.ItemInHand;
            if (held == null || !PutOnCharacterInteraction.TryGetTarget(victim, slot, held, out _, out _))
            {
                return false;
            }

            request = new Request(new PutOnCharacterInteraction(victim, slot, held, seconds), held, blind, isPut: true);
            return true;
        }
    }
}
