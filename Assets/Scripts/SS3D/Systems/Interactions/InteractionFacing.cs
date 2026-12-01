using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Interactions
{
    /// <summary>Where an interaction reaches, and so which way it turns the acting body.</summary>
    public static class InteractionFacing
    {
        /// <summary>Where the hand goes: the drop point for a drop, else the target object, else the clicked point.</summary>
        public static Vector3 ResolveTargetPoint(IInteraction interaction, InteractionEvent interactionEvent)
        {
            if (interaction.GetGenericName() != "Drop" && interactionEvent.Target is IGameObjectProvider provider
                && provider.GameObject != null)
            {
                return provider.GameObject.transform.position;
            }

            if (interactionEvent.HasPoint)
            {
                return interactionEvent.Point;
            }

            return interactionEvent.Source?.GameObject != null
                ? interactionEvent.Source.GameObject.transform.position
                : Vector3.zero;
        }

        /// <summary>
        /// The point the body turns toward: <paramref name="targetPoint"/>, or <paramref name="bodyPosition"/> (no
        /// turn) for a clipless interaction on an item the body holds (Use on a flashlight). A hand sits further out
        /// than the facing's minimum distance, though it gives no direction to turn to.
        /// </summary>
        public static Vector3 FacingPoint(Vector3 bodyPosition, InteractionEvent interactionEvent, int clip,
            Vector3 targetPoint) =>
            clip == InteractionAnimation.None && ActsOnHeldItem(interactionEvent) ? bodyPosition : targetPoint;

        /// <summary>Whether the interaction acts on an item in the acting body's own hands.</summary>
        private static bool ActsOnHeldItem(InteractionEvent interactionEvent)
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
