using UnityEngine.UIElements;

namespace SS3D.UI.StoragePanel
{
    /// <summary>
    /// Whether a slot found by its bounds is what the pointer is really on. The HUD, the storage panels and the shell's windows are
    /// documents drawn over each other in one panel, so a slot under a window still has the pointer within its bounds.
    /// </summary>
    public static class PointerCover
    {
        /// <summary>
        /// <paramref name="picked"/>, what the pointer is on (null for nothing), belongs to another document than
        /// <paramref name="slot"/>: a window's frame, or a panel's edge over the HUD.
        /// </summary>
        public static bool Covers(VisualElement picked, VisualElement slot) => picked != null && DocumentOf(picked) != DocumentOf(slot);

        /// <summary>The document's root: the element right under the panel's own.</summary>
        private static VisualElement DocumentOf(VisualElement element)
        {
            while (element.hierarchy.parent?.hierarchy.parent != null)
            {
                element = element.hierarchy.parent;
            }

            return element;
        }
    }
}
