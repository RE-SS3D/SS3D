using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// Touching the crystal (electricity.md §2, /tg/ <c>supermatter_crystal.dm</c> <c>attack_hand</c> and
    /// <c>attackby</c>): with an empty hand the toucher is dusted; with an item in hand the item is consumed.
    /// </summary>
    public sealed class SupermatterTouchInteraction : IInteraction
    {
        private readonly SupermatterCrystal _crystal;

        public SupermatterTouchInteraction(SupermatterCrystal crystal) => _crystal = crystal;

        public int Priority => 10;

        public string GetName(InteractionEvent interactionEvent) =>
            HeldItem(interactionEvent) is Item item ? "Touch with " + item.Name : "Touch";

        public string GetGenericName() => "TouchSupermatter";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _crystal != null
            && (interactionEvent.Source is Hand || interactionEvent.Source is Item)
            && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            Item item = HeldItem(interactionEvent);
            if (item != null)
            {
                _crystal.ServerConsume(item);
                return false;
            }

            if (interactionEvent.Source is Hand hand)
                _crystal.ServerTouchedBy(hand.gameObject);

            return false;
        }

        private static Item HeldItem(InteractionEvent interactionEvent) => interactionEvent.Source switch
        {
            Item item => item,
            Hand hand when !hand.IsEmpty() => hand.ItemInHand,
            _ => null,
        };
    }
}
