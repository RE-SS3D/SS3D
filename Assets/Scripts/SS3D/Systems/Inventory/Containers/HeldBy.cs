using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Whether an item is in the hands of the body acting. A held item's colliders are off, so the reach check refuses
    /// it; items that work from the hand (a flashlight, a geiger counter) ask this instead.
    /// </summary>
    public static class HeldBy
    {
        /// <summary>Whether either hand of the body acting with <paramref name="source"/> holds <paramref name="item"/>.</summary>
        public static bool BodyOf(IInteractionSource source, Item item)
        {
            if (source is not Hand hand || item == null)
                return false;

            Hands hands = hand.GetComponentInParent<Hands>();
            if (hands == null)
                return false;

            foreach (Hand candidate in hands.PlayerHands)
            {
                if (candidate != null && candidate.ItemInHand == item)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Whether a body other than the one acting with <paramref name="source"/> holds or carries <paramref name="item"/>. The
        /// reach check alone lets it through, measuring to the item's middle.
        /// </summary>
        public static bool AnotherBodyThan(IInteractionSource source, Item item)
        {
            Hands carrier = item != null && item.Container != null ? item.Container.GetComponentInParent<Hands>() : null;
            return carrier != null && carrier != source?.GetActorComponent<Hands>();
        }

        /// <summary>
        /// Whether the hand acting can get at <paramref name="item"/>, wherever it is: loose and in reach, in a hand, worn, or in
        /// a bag or an open panel. Never on another body or in something shut.
        /// </summary>
        public static bool CanReach(InteractionEvent interactionEvent, Item item)
        {
            Hand hand = HeldItems.GetActingHand(interactionEvent);
            if (item == null || hand == null || !hand.CanActNow())
                return false;

            return item.Container == null ? InteractionExtensions.RangeCheck(interactionEvent) : CarriedOrOpenTo(hand, item);
        }

        /// <summary><see cref="CanReach"/>, or in reach in an open locker or cart, where it is clicked like a loose one (<see cref="OpenStorage"/>).</summary>
        public static bool CanGetAt(InteractionEvent interactionEvent, Item item)
        {
            Hand hand = HeldItems.GetActingHand(interactionEvent);
            return hand != null
                && (CanReach(interactionEvent, item)
                    || (OpenStorage.TryGet(item, out _) && OpenStorage.IsFreeToTake(item, hand) && InteractionExtensions.RangeCheck(interactionEvent)));
        }

        /// <summary>Whether <paramref name="hand"/>'s body carries the stored <paramref name="item"/>, at any depth, or has its container open.</summary>
        public static bool CarriedOrOpenTo(Hand hand, Item item)
        {
            Hands hands = hand != null ? hand.GetComponentInParent<Hands>() : null;
            AttachedContainer container = item != null ? item.Container : null;
            if (hands == null || container == null)
                return false;

            if (IsCarriedBy(hands, item))
                return true;

            // The server knows what each body has open; a client only knows its own panels.
            return hands.TryGetComponent(out ContainerViewer viewer)
                && (viewer.IsServerInitialized ? viewer.CanModifyContainer(container) : container.OpenPanel != null);
        }

        /// <summary>Whether the body with <paramref name="hands"/> carries <paramref name="item"/> at any depth: held, worn or packed.</summary>
        public static bool IsCarriedBy(Hands hands, Item item)
        {
            // A worn bag isn't the body's child, so its container is followed back to the body.
            for (AttachedContainer at = item != null ? item.Container : null; at != null; at = OwnerOf(at)?.Container)
            {
                if (at.GetComponentInParent<Hands>() is { } carrier)
                    return carrier == hands;
            }

            return false;
        }

        private static Item OwnerOf(AttachedContainer container) => container.GetComponentInParent<Item>();
    }
}
