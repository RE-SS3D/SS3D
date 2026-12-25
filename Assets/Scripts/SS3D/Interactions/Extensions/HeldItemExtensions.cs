using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Interactions.Extensions
{
    /// <summary>What the acting body has in its active hand, for verbs done to the item you hold.</summary>
    public static class HeldItemExtensions
    {
        /// <summary>The item in the acting body's active hand, or null.</summary>
        public static GameObject GetHeldObject(this IInteractionSource source) =>
            source?.GetActorComponent<IHandsController>()?.GetActiveInteractionSource()?.GameObject;

        /// <summary>
        /// The event's target has a <typeparamref name="T"/> and is in the acting body's active hand (the use key, or its own
        /// menu): eating it, drinking from it and opening it are done to the one you hold.
        /// </summary>
        public static bool TryGetHeldTarget<T>(this InteractionEvent interactionEvent, out T held)
            where T : Component
        {
            held = null;
            return interactionEvent?.Target is IGameObjectProvider target && target.GameObject != null
                && target.GameObject.TryGetComponent(out held)
                && interactionEvent.Source.GetHeldObject() == held.gameObject;
        }
    }
}
