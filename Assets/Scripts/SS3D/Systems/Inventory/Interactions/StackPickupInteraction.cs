using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Inventory.Interactions
{
    /// <summary>
    /// Picks a stack up onto the matching stack in hand (floor tiles onto floor tiles): a loose one, one in an open
    /// container, or the one in the other hand. Pickup needs an empty hand; this is its counterpart when the hand already
    /// holds the same item with room for it, and it beats whatever else a click with that stack could do.
    /// </summary>
    public sealed class StackPickupInteraction : IGrabInteraction, IClientInteractionSource, IHeldItemInteraction
    {
        /// <summary>
        /// Above every verb short of combat (a package wrapper would wrap its like, floor tiles would be laid on it).
        /// </summary>
        public const int StackPriority = 99;

        public int Priority => StackPriority;

        public InteractionClip Clip => InteractionClip.PickUp;

        public string GetName(InteractionEvent interactionEvent) => "Add to stack";

        // Same generic name as Pickup, so it plays the same reach or floor pickup.

        public Sprite GetIcon(InteractionEvent interactionEvent) =>
            Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Take);

        public bool CanInteract(InteractionEvent interactionEvent) =>
            TryResolve(interactionEvent, out _, out _) && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (TryResolve(interactionEvent, out Hand hand, out Item target))
            {
                hand.StackOnto(target);
            }

            return false;
        }

        private static bool TryResolve(InteractionEvent interactionEvent, out Hand hand, out Item target)
        {
            hand = interactionEvent?.Source?.GetRootSource() as Hand;
            target = interactionEvent?.Target.GetComponent<Item>();
            return interactionEvent?.Source is Item && hand != null && target != null
                && (OpenStorage.IsFreeToTake(target, hand) || InOtherHand(hand, target))
                && hand.CanStackOnto(target);
        }

        private static bool InOtherHand(Hand hand, Item target)
        {
            Hands hands = hand.HandsController != null ? hand.HandsController : hand.GetComponentInParent<Hands>();
            if (hands == null)
            {
                return false;
            }

            foreach (Hand other in hands.PlayerHands)
            {
                if (other != null && other != hand && other.ItemInHand == target)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
