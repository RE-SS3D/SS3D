#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using FishNet.Object;
using SS3D.Interactions;
using UnityEngine;

namespace SS3D.Systems.Interactions
{
    /// <summary>Automation only: runs a named interaction as the owner's click would, for scenarios and automation drivers.</summary>
    public static class InteractionTestRunner
    {
        /// <summary>
        /// Client, owner: picks <paramref name="genericName"/> from the active hand's interactions on <paramref name="target"/>
        /// at <paramref name="point"/> under <paramref name="intent"/>, then sends it through the same server RPC as a click, so
        /// the server revalidates range, intent and gameplay gates. Returns why it could not be sent, or null.
        /// </summary>
        public static string RunInteractionForTesting(this InteractionController controller, GameObject target, Vector3 point,
            string genericName, IntentType intent)
        {
            if (controller.OwnerIntent != intent)
            {
                controller.RequestToggleIntent();
            }

            List<InteractionEntry> viable = controller.GetViableInteractionsFromTarget(target, true, point, Vector3.up, out InteractionEvent interactionEvent);
            InteractionEntry entry = viable.Find(e => e.Interaction.GetGenericName() == genericName);
            if (entry.Interaction == null)
            {
                return $"No viable '{genericName}' on {target.name}; viable: "
                    + string.Join(", ", viable.Select(e => e.Interaction.GetGenericName()));
            }

            interactionEvent.Target = entry.Target ?? interactionEvent.Target;
            if (!InteractionDispatch.TryGetNetworkTarget(interactionEvent, out NetworkObject networkTarget))
            {
                return $"'{genericName}' target on {target.name} has no NetworkObject";
            }

            if (!controller.BeginOwnerInteraction(entry.Interaction, interactionEvent))
            {
                return $"'{genericName}' dropped: a hand action is still in flight";
            }

            controller.SendRunInteraction(networkTarget, point, entry);
            return null;
        }
    }
}
#endif
