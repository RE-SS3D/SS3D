using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace SS3D.Systems.Inputs
{
    /// <summary>
    /// Reads the keys an action is bound to straight from the device, for keys held with a click and for presses that a
    /// chord on the same button would take from the action. Follows rebinding. Not a gate: ask <c>enabled</c> for that.
    /// </summary>
    public static class HeldKey
    {
        /// <summary>One of the action's keys is down, and nobody is typing.</summary>
        public static bool IsDown(InputAction action)
        {
            if (action == null || InputInterface.IsCapturingText)
            {
                return false;
            }

            foreach (InputControl control in action.controls)
            {
                if (control is ButtonControl { isPressed: true })
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>One of the action's keys went down this frame, and nobody is typing.</summary>
        public static bool WentDown(InputAction action)
        {
            if (action == null || InputInterface.IsCapturingText)
            {
                return false;
            }

            foreach (InputControl control in action.controls)
            {
                if (control is ButtonControl { wasPressedThisFrame: true })
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The action's key is a mouse button, which a hand moves while it presses.</summary>
        public static bool IsOnMouse(InputAction action)
        {
            foreach (InputControl control in action.controls)
            {
                if (control.device is Mouse)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
