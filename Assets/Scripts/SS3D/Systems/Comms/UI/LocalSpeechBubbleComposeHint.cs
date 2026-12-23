using UnityEngine.UIElements;

namespace SS3D.Systems.Comms.UI
{
    /// <summary>
    /// The key hints under the compose box, on every channel: which key steps through the in-character channels and
    /// which through the out-of-character ones. Each is a key cap, then what it does.
    /// </summary>
    internal static class LocalSpeechBubbleComposeHint
    {
        internal static VisualElement Build()
        {
            VisualElement hint = new() { pickingMode = PickingMode.Ignore };
            hint.AddToClassList("comms-draft__hint");

            Label first = Text("Tab", "comms-draft__key");
            first.AddToClassList("comms-draft__key--first");
            hint.Add(first);
            hint.Add(Text("IC Channels", "comms-draft__hint-text"));
            hint.Add(Text("Shift+Tab", "comms-draft__key"));
            hint.Add(Text("OOC Channels", "comms-draft__hint-text"));
            return hint;
        }

        private static Label Text(string text, string className)
        {
            Label label = new(text) { enableRichText = false, pickingMode = PickingMode.Ignore };
            label.AddToClassList(className);
            return label;
        }
    }
}
