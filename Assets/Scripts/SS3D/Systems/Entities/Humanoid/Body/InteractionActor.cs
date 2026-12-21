using FishNet.Object;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// The body behind an interaction: whoever's hand, held tool or item the event's source belongs to. Null for a source
    /// that no body holds (an NPC's or a machine's).
    /// </summary>
    public static class InteractionActor
    {
        public static HumanoidBodyStateMachine BodyOf(InteractionEvent interactionEvent)
        {
            if (interactionEvent?.Source is not IGameObjectProvider provider || provider.GameObject == null)
            {
                return null;
            }

            return provider.GameObject.GetComponentInParent<HumanoidBodyStateMachine>();
        }

        /// <summary>The body's NetworkObject, the one action lines, refusals and stance checks name.</summary>
        public static NetworkObject Of(InteractionEvent interactionEvent)
        {
            HumanoidBodyStateMachine body = BodyOf(interactionEvent);
            return body != null ? body.NetworkObject : null;
        }
    }
}
