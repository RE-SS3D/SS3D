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
        public static bool TryGetSource(InteractionEvent interactionEvent, out SubstanceContainer vessel) => TryGetHeld(interactionEvent, out vessel);

        /// <summary>What the acting hand holds, when it is a <typeparamref name="T"/>.</summary>
        public static bool TryGetHeld<T>(InteractionEvent interactionEvent, out T held)
        {
            held = default;
            IInteractionSource source = interactionEvent?.Source;
            if (source is IGameObjectProvider provider && provider.GameObject != null && provider.GameObject.TryGetComponent(out held))
            {
                return true;
            }

            GameObject inHand = source.GetHeldObject();
            return inHand != null && inHand.TryGetComponent(out held);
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
    }
}
