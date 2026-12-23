using System;
using SS3D.UI.MachineInterface.Components;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.WardTakahashi
{
    /// <summary>The terminal's small pieces: text, icons, buttons and title bars.</summary>
    internal static class WtParts
    {
        /// <summary>What <see cref="WtTyping"/> writes in one after another.</summary>
        public const string LineClass = "wt-line";

        /// <summary>The titles' face; the rest is the text face.</summary>
        public const string TitleClass = "wt-title";

        public static Label Text(string text, params string[] classNames)
        {
            Label label = new(text) { pickingMode = PickingMode.Ignore };
            AddClasses(label, classNames);
            return label;
        }

        public static VisualElement Box(params string[] classNames)
        {
            VisualElement box = new();
            AddClasses(box, classNames);
            return box;
        }

        /// <summary>One of the project's icons, tinted (WardTakahashi.uss, <c>wt-icon--*</c>).</summary>
        public static VisualElement Icon(string name)
        {
            VisualElement icon = Box("wt-icon", "wt-icon--" + name);
            icon.pickingMode = PickingMode.Ignore;
            return icon;
        }

        public static void SetIcon(VisualElement icon, ref string current, string name)
        {
            icon.RemoveFromClassList("wt-icon--" + current);
            icon.AddToClassList("wt-icon--" + name);
            current = name;
        }

        /// <summary>A button with an icon beside its text, which is the returned label.</summary>
        public static (Button Button, Label Label) IconButton(string icon, string text, string className, Action clicked)
        {
            Button button = new(clicked);
            AddClasses(button, "wt-button", className, LineClass);
            Label label = Text(text);
            button.Add(Icon(icon));
            button.Add(label);
            return (button, label);
        }

        public static void ApplyTone(VisualElement element, StatusTone tone)
        {
            element.EnableInClassList("wt-warn", tone == StatusTone.Warning);
            element.EnableInClassList("wt-danger", tone == StatusTone.Danger);
        }

        private static void AddClasses(VisualElement element, params string[] classNames)
        {
            foreach (string className in classNames)
            {
                element.AddToClassList(className);
            }
        }
    }
}
