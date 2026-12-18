using SS3D.Systems.Inventory.Containers;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// What the throw key does while a tool is held aimed (<see cref="IAimedTool"/>): it turns what the tool does, and
    /// with Shift mirrors it, instead of readying a throw.
    /// </summary>
    public static class AimedToolKey
    {
        /// <summary>Owner: the key went down; false leaves it to throwing.</summary>
        public static bool TryTurn(Component body)
        {
            if (!body.TryGetComponent(out InteractionController controller) || !controller.IsAimingTool
                || !body.TryGetComponent(out Hands hands))
            {
                return false;
            }

            hands.CmdTurnAimedTool(Keyboard.current != null && Keyboard.current.shiftKey.isPressed);
            return true;
        }

        /// <summary>Server: turns the tool in the selected hand of <paramref name="hands"/>, if it is one that is aimed.</summary>
        public static void ServerTurn(Hands hands, bool flip)
        {
            if (AimHold.TryGetTool(hands, out IAimedTool tool))
            {
                tool.ServerTurn(flip);
            }
        }
    }
}
