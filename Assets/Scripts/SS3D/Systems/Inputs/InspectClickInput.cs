#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Attributes;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Inputs
{
    /// <summary>
    /// The admin inspector's chord (Documents/architecture/2026-12_admin-inspector.md, Decision 1): Ctrl+Shift+click opens
    /// the inspector on what is under the mouse. The inspector's host arms it while the local player is an Administrator;
    /// while armed and held, Ctrl-drag and Shift-search stand down, and the host takes the click. For anyone else the
    /// chord does nothing special. Kept in Inputs so Interactions can read it without depending on Admin.
    /// </summary>
    public static class InspectClickInput
    {
        /// <summary>What the Controls tab shows for the chord.</summary>
        public const string ChordText = "Hold Ctrl+Shift + click";

        /// <summary>Set by the inspector's host: true while the local player is an Administrator.</summary>
        public static bool Armed { get; set; }

        /// <summary>Ctrl and Shift (either side) are both down.</summary>
        public static bool IsChordHeld()
        {
            Keyboard keyboard = Keyboard.current;
            return keyboard != null && keyboard.ctrlKey.isPressed && keyboard.shiftKey.isPressed;
        }

        /// <summary>The chord is armed and held: a click now inspects, so other modifier clicks stand down.</summary>
        public static bool IsClaimed() => Armed && IsChordHeld();

        [SessionReset(StateScope.Session, ResetExpect.Clears, Reason = "an inspect click armed in the last session")]
        private static int ResetStatics()
        {
            int found = Armed ? 1 : 0;
            Armed = false;
            return found;
        }
    }
}
