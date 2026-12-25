using System;
using SS3D.Systems.Inputs;
using SS3D.Systems.Inventory.Interactions;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// The owner's Alt+click (owner, 2026-12-25), asked by <see cref="InteractionController"/> before a primary click's
    /// interaction: it opens or closes the view of the container under the cursor (<see cref="ViewContainerInteraction"/>)
    /// through the same Discover/RPC path as the radial petal, whatever the plain click there would do. With no container it
    /// can view, the click does nothing. Inventory slots ask <see cref="IsModifierHeld"/> themselves.
    /// </summary>
    public static class OpenClickInput
    {
        /// <summary>The open key (<see cref="InputSubSystem.OpenModifier"/>, Alt by default) is down.</summary>
        /// <param name="inputSystem">The input subsystem, or null before the caller has it.</param>
        public static bool IsModifierHeld(InputSubSystem inputSystem)
        {
            return inputSystem != null && inputSystem.OpenModifier.enabled && HeldKey.IsDown(inputSystem.OpenModifier);
        }

        /// <summary>Handles a primary click if it is an open click, and returns whether it was one.</summary>
        /// <param name="inputSystem">Holds the open key.</param>
        /// <param name="runEntryOf">Runs the viable entry of that interaction type under the cursor the way a click does.</param>
        public static bool TryHandle(InputSubSystem inputSystem, Func<Type, bool> runEntryOf)
        {
            if (!IsModifierHeld(inputSystem))
            {
                return false;
            }

            runEntryOf(typeof(ViewContainerInteraction));
            return true;
        }
    }
}
