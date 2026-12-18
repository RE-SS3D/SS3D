using FishNet.Object;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Humanoid.Body;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>Who is using a disposal unit: the body behind a hand.</summary>
    internal static class DisposalActor
    {
        public static NetworkObject Of(InteractionEvent interactionEvent)
        {
            if (interactionEvent?.Source is not IGameObjectProvider provider || provider.GameObject == null)
            {
                return null;
            }

            HumanoidBodyStateMachine body = provider.GameObject.GetComponentInParent<HumanoidBodyStateMachine>();
            return body != null ? body.NetworkObject : null;
        }

        /// <summary>Where whoever is doing it stands; <paramref name="fallback"/> when there is no body.</summary>
        public static UnityEngine.Vector3 PositionOf(InteractionEvent interactionEvent, UnityEngine.Vector3 fallback)
        {
            NetworkObject actor = Of(interactionEvent);
            return actor != null ? actor.transform.position : fallback;
        }
    }
}
