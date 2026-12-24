#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using FishNet.Object;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Systems.Interactions
{
    /// <summary>Automation only: runs an interaction, by its id's name, as the owner's click would, for scenarios and automation drivers.</summary>
    public static class InteractionTestRunner
    {
        /// <summary>
        /// Client, owner: picks the interaction named <paramref name="interactionName"/> (<see cref="Named"/>) from the active
        /// hand's interactions on <paramref name="target"/>
        /// at <paramref name="point"/> under <paramref name="intent"/>, then sends it through the same server RPC as a click, so
        /// the server revalidates range, intent and gameplay gates. Returns why it could not be sent, or null.
        /// </summary>
        public static string RunInteractionForTesting(this InteractionController controller, GameObject target, Vector3 point,
            string interactionName, IntentType intent)
        {
            if (controller.OwnerIntent != intent)
            {
                controller.RequestToggleIntent();
            }

            List<InteractionEntry> viable = controller.GetViableInteractionsFromTarget(target, true, point, Vector3.up, out InteractionEvent interactionEvent);
            InteractionEntry entry = viable.Find(e => Named(e.Interaction, interactionName));
            if (entry.Interaction == null)
            {
                return $"No viable '{interactionName}' on {target.name}; viable: "
                    + string.Join(", ", viable.Select(e => e.Interaction.Id.Name));
            }

            interactionEvent.Target = entry.Target ?? interactionEvent.Target;
            if (!InteractionDispatch.TryGetNetworkTarget(interactionEvent, out NetworkObject networkTarget))
            {
                return $"'{interactionName}' target on {target.name} has no NetworkObject";
            }

            if (!controller.BeginOwnerInteraction(entry.Interaction, interactionEvent))
            {
                return $"'{interactionName}' dropped: a hand action is still in flight";
            }

            controller.SendRunInteraction(networkTarget, point, entry);
            return null;
        }

        /// <summary>Client, owner: the id's name of the interaction a plain click on <paramref name="target"/> at <paramref name="point"/> runs, or null.</summary>
        public static string ClickForTesting(this InteractionController controller, GameObject target, Vector3 point)
        {
            List<InteractionEntry> viable = controller.GetViableInteractionsFromTarget(target, true, point, Vector3.up, out _);
            int index = InteractionPipeline.DefaultIndex(viable);
            return index < 0 ? null : viable[index].Interaction.Id.Name;
        }

        /// <summary>
        /// Whether <paramref name="interaction"/> goes by <paramref name="name"/>: its id's <see cref="InteractionId.Name"/> (the
        /// variant, else the type's name), or the name of a type it derives from, so "DragInteraction" also finds the menu-only drag.
        /// </summary>
        public static bool Named(IInteraction interaction, string name)
        {
            if (interaction.Id.Name == name)
            {
                return true;
            }

            for (Type type = interaction.GetType(); type != null; type = type.BaseType)
            {
                if (type.Name == name)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
#endif
