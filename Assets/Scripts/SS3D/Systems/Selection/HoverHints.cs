#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;

namespace SS3D.Systems.Selection
{
    /// <summary>
    /// Whether this player sees hover hints: the outline on whatever the cursor is over
    /// (<c>InteractionOutlineView</c>) and the name label that follows the cursor
    /// (<c>ExamineOverlaySubSystem</c>). Purely what this player sees: the player setting pushes
    /// <see cref="SetEnabled"/>, nothing is synced, and interaction logic never reads it (the outline driver still
    /// evaluates what the click would do, so a construction ghost hides the same either way). Holding examine still
    /// opens the detailed read, since that is asked for, not a hint.
    /// <para>
    /// Pushed, not read: Selection, Interactions and the examine overlay must not depend on Settings
    /// (<c>SystemsFolderCycleTests</c>). On until something turns it off, so a scene without the settings system
    /// keeps its hints.
    /// </para>
    /// </summary>
    public static class HoverHints
    {
        /// <summary>Whether hover outlines and the cursor name label show.</summary>
        public static bool Enabled { get; private set; } = true;

        /// <summary>After <see cref="Enabled"/> changes, with the new value; listeners redraw what is under the cursor.</summary>
        public static event Action<bool> Changed;

        public static void SetEnabled(bool on)
        {
            if (Enabled == on)
            {
                return;
            }

            Enabled = on;
            Changed?.Invoke(on);
        }
    }
}
