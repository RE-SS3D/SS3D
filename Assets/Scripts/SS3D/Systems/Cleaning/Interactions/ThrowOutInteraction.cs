using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// Flings everything in a held bucket at where the player clicked, a few metres off (cleaning.md §3): it splashes down
    /// along the way it was thrown or, aimed at a sink, goes down the drain. Pour out empties it at your feet instead.
    /// </summary>
    public sealed class ThrowOutInteraction : IInteraction
    {
        // Times as far as a hand reaches that a throw carries.
        private const float Reach = 3f;

        public string GetName(InteractionEvent interactionEvent) => interactionEvent.Target is Sink ? "Throw in" : "Throw out";

        public string GetGenericName() => "ThrowOut";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Discard;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            return interactionEvent.HasPoint
                   && interactionEvent.Source.GetRootSource() is Hand
                   && TryGetHeld(interactionEvent, out Spillable bucket) && bucket.CanThrowOut
                   && InteractionExtensions.RangeCheck(interactionEvent, Reach);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (TryGetHeld(interactionEvent, out Spillable bucket))
            {
                bucket.ServerThrowOut(interactionEvent.Point, interactionEvent.Target as Sink);
            }

            return false;
        }

        private static bool TryGetHeld(InteractionEvent interactionEvent, out Spillable bucket)
        {
            bucket = null;
            return interactionEvent.Source is IGameObjectProvider held && held.GameObject.TryGetComponent(out bucket);
        }
    }
}
