using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Systems.Substances.Interactions
{
    /// <summary>Opens the sealed can in the hand, with the other hand on its tab. It stays open.</summary>
    public sealed class OpenContainerInteraction : IInteraction
    {
        /// <summary>The name <see cref="Entities.Humanoid.Body.InteractionAnimation"/> picks the can opening by.</summary>
        internal const string GenericName = "OpenCan";

        public int Priority => 20;

        public string GetName(InteractionEvent interactionEvent) => "Open";

        public string GetGenericName() => GenericName;

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Open;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            DrinkableContainer.TryGetHeld(interactionEvent, out DrinkableContainer held, out _) && held.Container.Locked;

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (DrinkableContainer.TryGetHeld(interactionEvent, out DrinkableContainer held, out _))
            {
                held.Container.SetLocked(false);
            }

            return false;
        }
    }
}
