using UnityEngine.UIElements;

namespace SS3D.Systems.Comms.UI
{
    /// <summary>
    /// The key hints under the out-of-character compose box (the UI bible's ooc-column card): a key cap, what it does, a
    /// key cap, what it does. Built here, in the speech overlay's own sheet (LocalSpeechBubble.uss), since the OOC
    /// column's sheet is not loaded on this layer; the key cap looks the same as the column's.
    /// </summary>
    internal static class LocalSpeechBubbleComposeHint
    {
        /// <summary>The row, hidden until the compose box is out of character; it hangs under the box, centred on it.</summary>
        internal static VisualElement Build()
        {
            VisualElement hint = new() { pickingMode = PickingMode.Ignore };
            hint.AddToClassList("comms-draft__hint");
            hint.style.display = DisplayStyle.None;

            AddPair(hint, "Enter", "send", first: true);
            AddPair(hint, "Tab", "channel", first: false);
            AddPair(hint, "Esc", "cancel", first: false);
            return hint;
        }

        private static void AddPair(VisualElement hint, string key, string action, bool first)
        {
            Label cap = KeyCap(key);
            if (first)
            {
                // The 6 px gap between items is a left margin; the row's outer edge carries none.
                cap.style.marginLeft = 0;
            }

            hint.Add(cap);
            hint.Add(Text(action, "comms-draft__hint-text"));
        }

        /// <summary>One key cap; the voice typing chip's Tab wears it too.</summary>
        internal static Label KeyCap(string key) => Text(key, "comms-draft__key");

        private static Label Text(string text, string className)
        {
            Label label = new(text) { enableRichText = false, pickingMode = PickingMode.Ignore };
            label.AddToClassList(className);
            return label;
        }
    }
}
