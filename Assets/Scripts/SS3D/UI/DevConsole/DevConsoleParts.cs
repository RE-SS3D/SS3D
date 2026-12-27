using System;
using SS3D.Systems.IngameConsoleSystem.Commands;
using UnityEngine.UIElements;

namespace SS3D.UI.DevConsole
{
    /// <summary>The console's small parts: boxes, words, icons and icon buttons. The looks are in DevConsole.uss.</summary>
    internal static class DevConsoleParts
    {
        public static VisualElement Box(string cls, params VisualElement[] children)
        {
            VisualElement box = new() { pickingMode = PickingMode.Ignore };
            box.AddToClassList(cls);
            foreach (VisualElement child in children)
            {
                box.Add(child);
            }

            return box;
        }

        /// <summary>Takes what is left of a row, so what follows sits at its end.</summary>
        public static VisualElement Filler() => Box("con-fill");

        public static Label Text(string text, string cls)
        {
            Label label = new(text ?? string.Empty) { pickingMode = PickingMode.Ignore, enableRichText = false };
            label.AddToClassList("con-text");
            label.AddToClassList(cls);
            return label;
        }

        /// <summary>Text with colour tags in it (<see cref="DevConsoleWords"/> escapes what is typed).</summary>
        public static Label RichText(string cls)
        {
            Label label = Text(string.Empty, cls);
            label.enableRichText = true;
            return label;
        }

        public static VisualElement Icon(string name, string cls = null)
        {
            VisualElement icon = Box("con-icon");
            icon.AddToClassList("con-icon--" + name);
            if (cls != null)
            {
                icon.AddToClassList(cls);
            }

            return icon;
        }

        /// <summary>An icon to click. Not a <see cref="Button"/>: it takes no focus, so the line keeps the keyboard.</summary>
        public static VisualElement IconButton(string icon, string name, Action clicked)
        {
            VisualElement button = Box("con-btn", Icon(icon));
            button.name = name;
            button.pickingMode = PickingMode.Position;
            button.AddManipulator(new Clickable(clicked));
            return button;
        }

        /// <summary>A key's name on a cap.</summary>
        public static Label Key(string key) => Text(key, "con-key");

        /// <summary>An argument as the strip and the list write it: its name, and the default it takes when left out.</summary>
        public static string Argument(CommandParameter parameter)
        {
            string name = parameter.Kind == ParameterKind.Rest ? parameter.Name + "…" : parameter.Name;
            return string.IsNullOrEmpty(parameter.DefaultLabel) ? name : $"{name}={parameter.DefaultLabel}";
        }
    }
}
