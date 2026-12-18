using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// What the actor of an interaction holds. The answer is the same from a world click, where <c>Source</c> is the
    /// held <see cref="Item"/>, and from the inventory HUD radial, where it is the <see cref="Hand"/> (decision 21).
    /// </summary>
    public static class HeldItems
    {
        /// <summary>Resolves the hand executing <paramref name="interactionEvent"/>.</summary>
        public static Hand GetActingHand(InteractionEvent interactionEvent)
        {
            if (interactionEvent?.Source == null)
            {
                return null;
            }

            if (interactionEvent.Source is Hand directHand)
            {
                return directHand;
            }

            if (interactionEvent.Source.GetRootSource() is Hand rootHand)
            {
                return rootHand;
            }

            Hands hands = interactionEvent.Source.GetActorComponent<Hands>();
            return hands != null ? hands.SelectedHand : null;
        }

        /// <summary>The item held in the actor's selected hand.</summary>
        public static Item GetHeldItem(InteractionEvent interactionEvent)
        {
            Hand hand = GetActingHand(interactionEvent);
            if (hand != null)
            {
                return hand.ItemInHand;
            }

            return interactionEvent?.Source as Item;
        }

        /// <summary>Whether what the actor holds is the item of <paramref name="assetId"/>.</summary>
        public static bool Holds(InteractionEvent interactionEvent, string assetId)
        {
            Item held = GetHeldItem(interactionEvent);
            return held != null && held.Asset != null && held.Asset.Id == assetId;
        }

        /// <summary>True when either hand of the acting body holds <paramref name="targetItem"/> (decision 20).</summary>
        public static bool IsItemInActorHands(IInteractionSource source, Item targetItem)
        {
            if (source == null || targetItem == null)
            {
                return false;
            }

            Hands hands = source.GetActorComponent<Hands>();
            if (hands == null && source is Hand directHand)
            {
                hands = directHand.GetComponentInParent<Hands>();
            }

            if (hands == null)
            {
                return false;
            }

            foreach (Hand candidate in hands.PlayerHands)
            {
                if (candidate != null && candidate.ItemInHand == targetItem)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
