using System;
using SS3D.Core;
using SS3D.Systems.Examine;
using SS3D.Systems.Inputs;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Selection;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// The owner's Shift+click, asked by <see cref="InteractionController"/> before a primary click's interaction: on
    /// another character it runs <see cref="SearchInteraction"/> through the same Discover/RPC path as the radial petal.
    /// Anywhere else the click goes on as usual. Shift is examine-only (2026-07 input scheme; running is Space or Caps Lock).
    /// </summary>
    public static class SearchClickInput
    {
        /// <summary>
        /// Shift (either side) is down. Read from the keyboard, because <see cref="InputSubSystem.DetailedExamine"/>'s
        /// IsPressed can lag behind the device; the action counts too.
        /// </summary>
        /// <param name="inputSystem">The input subsystem, or null before the controller has it.</param>
        /// <remarks>False while an admin holds the inspector's Ctrl+Shift (<see cref="InspectClickInput"/>).</remarks>
        public static bool IsModifierHeld(InputSubSystem inputSystem)
        {
            if (InspectClickInput.IsClaimed())
            {
                return false;
            }

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null
                && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed))
            {
                return true;
            }

            return inputSystem != null && inputSystem.DetailedExamine.IsPressed();
        }

        /// <summary>Runs Search if the selection under the cursor is another character, and returns whether it did.</summary>
        /// <param name="controller">The owner's interaction controller, on or above the body's <see cref="HumanInventory"/>.</param>
        /// <param name="selection">The controller's selection subsystem; looked up and stored if it is still null.</param>
        /// <param name="runEntryByName">Runs the viable entry with that name under the cursor the way a click does.</param>
        public static bool TryHandle(Component controller, ref SelectionSubSystem selection, Func<string, bool> runEntryByName)
        {
            if (selection == null)
            {
                SubSystems.TryGet(out selection);
            }

            if (!CharacterExamineTargetUtility.TryResolveFromSelectable(
                    selection?.GetCurrentSelectable(),
                    out _,
                    out HumanInventory victimInventory))
            {
                return false;
            }

            HumanInventory selfInventory = controller.GetComponent<HumanInventory>();
            if (selfInventory == null)
            {
                selfInventory = controller.GetComponentInChildren<HumanInventory>();
            }

            if (!CharacterLootUtility.IsOtherCharacter(selfInventory, victimInventory))
            {
                return false;
            }

            return runEntryByName(SearchInteraction.GenericName);
        }
    }
}
