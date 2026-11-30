using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Interactions
{
    /// <summary>Which way an interaction turns the acting body.</summary>
    public static class InteractionFacing
    {
        /// <summary>
        /// Whether the interaction acts on an item in the acting body's own hands (Use on a flashlight). That gives
        /// no direction to turn to, though a hand sits further out than the facing's minimum distance.
        /// </summary>
        public static bool ActsOnHeldItem(InteractionEvent interactionEvent)
        {
            if (interactionEvent.Source is not Hand hand || interactionEvent.Target is not IGameObjectProvider provider
                || provider.GameObject == null || !provider.GameObject.TryGetComponent(out Item item))
            {
                return false;
            }

            Hands hands = hand.GetComponentInParent<Hands>();
            if (hands == null)
            {
                return false;
            }

            foreach (Hand candidate in hands.PlayerHands)
            {
                if (candidate != null && candidate.ItemInHand == item)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
