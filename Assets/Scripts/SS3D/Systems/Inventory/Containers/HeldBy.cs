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
    }
}
