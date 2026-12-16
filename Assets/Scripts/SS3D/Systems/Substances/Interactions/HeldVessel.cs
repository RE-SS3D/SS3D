using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// The vessel a hand verb works with: the held one, whether the event's source is the held item (a world click) or the hand
    /// itself (the menu over an inventory slot, the use key).
    /// </summary>
    public static class HeldVessel
    {
        /// <summary>The vessel in the acting hand, as the source of a pour.</summary>
        public static bool TryGetSource(InteractionEvent interactionEvent, out SubstanceContainer vessel)
        {
            vessel = null;
            IInteractionSource source = interactionEvent?.Source;
            if (source is IGameObjectProvider provider && provider.GameObject != null
                && provider.GameObject.TryGetComponent(out vessel))
            {
                return true;
            }

            GameObject held = ActiveHeldObject(source);
            return held != null && held.TryGetComponent(out vessel);
        }

        /// <summary>
        /// The event's target is a vessel in the acting hand (the use key, or its own menu): drinking from it, opening it and
        /// setting its amount are done to the one you hold.
        /// </summary>
        public static bool TryGetHeldTarget(InteractionEvent interactionEvent, out SubstanceContainer vessel)
        {
            vessel = null;
            if (interactionEvent?.Target is not IGameObjectProvider target || target.GameObject == null
                || !target.GameObject.TryGetComponent(out vessel))
            {
                return false;
            }

            return ActiveHeldObject(interactionEvent.Source) == vessel.gameObject;
        }

        /// <summary>A vessel the hand verbs work with at all: not a mop, and not locked.</summary>
        public static bool IsUsable(SubstanceContainer vessel) => vessel != null && vessel.PoursByHand && !vessel.Locked;

        /// <summary>
        /// <paramref name="vessel"/> is held or carried by a body that isn't the actor's: another player's hands are not a target
        /// (Decision 8).
        /// </summary>
        public static bool IsOnAnotherBody(InteractionEvent interactionEvent, SubstanceContainer vessel)
        {
            IHandsController carrier = vessel != null ? vessel.GetComponentInParent<IHandsController>() : null;
            return carrier != null && !ReferenceEquals(carrier, interactionEvent?.Source?.GetActorComponent<IHandsController>());
        }

        // The item in the acting body's active hand.
        private static GameObject ActiveHeldObject(IInteractionSource source)
        {
            IHandsController hands = source?.GetActorComponent<IHandsController>();
            IInteractionSource tool = hands?.GetActiveInteractionSource();
            return tool?.GameObject;
        }
    }
}
