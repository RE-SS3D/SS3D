using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// Flings everything in a held bucket or water jug at where the player clicked, a few metres off (cleaning.md §3): it splashes down
    /// along the way it was thrown or, aimed at a sink, goes down the drain. Pour out empties it at your feet instead. Picked from the
    /// menu: a plain click puts the bucket down (owner, 2026-12-29).
    /// </summary>
    public sealed class ThrowOutInteraction : IInteraction, IMenuOnlyInteraction
    {
        // Times as far as a hand reaches that a throw carries.
        private const float Reach = 3f;

        public string GetName(InteractionEvent interactionEvent) => interactionEvent.Target is Sink ? "Throw in" : "Throw out";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Discard;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            return interactionEvent.HasPoint
                   && interactionEvent.Source.GetRootSource() is Hand
                   && TryGetHeld(interactionEvent, out Spillable bucket) && bucket.CanThrowOut
                   && InReach(interactionEvent);
        }

        // Every hand verb shares the hand's reach (InteractionExtensions.RangeCheck); a throw carries Reach times as far
        // across, up to the hand's reach up and down, and not through a wall.
        private static bool InReach(InteractionEvent interactionEvent)
        {
            if (interactionEvent.Source.GetComponentInTree<IInteractionRangeLimit>(out IGameObjectProvider provider) == null)
            {
                return true;
            }

            Vector3 origin = provider is IInteractionOriginProvider reaching ? reaching.ReachOrigin : provider.GameObject.transform.position;
            RangeLimit hand = interactionEvent.Source.GetRange();
            RangeLimit range = new(hand.Horizontal * Reach, hand.Vertical);
            return range.IsInRange(origin, interactionEvent.Point)
                   && InteractionExtensions.IsReachUnobstructed(origin, interactionEvent.Point, interactionEvent.Target);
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
