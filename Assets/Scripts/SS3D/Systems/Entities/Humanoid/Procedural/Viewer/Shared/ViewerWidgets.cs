using System;
using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Tile.MapEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The workbench panel's building blocks, shared by every mode's plates: plain elements, labels, buttons, rows of choices and
    /// number boxes. Every part adds what follows the state to <see cref="Refreshers"/>, which the panel runs every frame.
    /// </summary>
    internal sealed class ViewerWidgets
    {
        /// <summary>The classes that give a tool or a choice its colour start with this (<c>ih-hue-move</c>); the stylesheet defines them.</summary>
        internal const string HuePrefix = "ih-hue-";

        /// <summary>What follows the modes' state, run every frame while the panel shows.</summary>
        internal List<Action> Refreshers { get; } = new();

        /// <summary>The frame a number box last let go of the keyboard with Enter or Escape (the viewer's keys skip that key).</summary>
        internal int LeftTextFrame { get; private set; } = -10;

        /// <summary>The undo a number's scrub is, by what the viewer edits now (<see cref="ViewerScrub"/>); null: none.</summary>
        internal Func<ViewerScrubEdit> ScrubEdits { get; set; }

        internal static VisualElement El(VisualElement parent, params string[] classes)
        {
            VisualElement element = new();
            AddClasses(element, classes);
            parent?.Add(element);
            return element;
        }

        internal static Label Txt(VisualElement parent, string text, params string[] classes)
        {
            Label label = new(text) { pickingMode = PickingMode.Ignore };
            AddClasses(label, classes);
            parent?.Add(label);
            return label;
        }

        /// <summary>A button: a label with a click, so the runtime theme's button look never shows.</summary>
        internal static Label Btn(VisualElement parent, string text, Action click, params string[] classes)
        {
            Label button = new(text);
            button.AddToClassList("ih-btn");
            AddClasses(button, classes);
            button.AddManipulator(new Clickable(() => click?.Invoke()));
            parent?.Add(button);
            return button;
        }

        private static void AddClasses(VisualElement element, string[] classes)
        {
            foreach (string name in classes)
            {
                if (!string.IsNullOrEmpty(name))
                {
                    element.AddToClassList(name);
                    if (name.StartsWith(HuePrefix, StringComparison.Ordinal))
                    {
                        // A class that names a hue also marks the element as one that shows it.
                        element.AddToClassList("ih-hued");
                    }
                }
            }
        }

        /// <summary>A caption over a control: its own small column, returned.</summary>
        internal static VisualElement Group(VisualElement bar, string caption, Func<VisualElement, VisualElement> build)
        {
            VisualElement column = El(bar, "ih-group-col");
            Txt(column, caption, "ih-cap");
            build(column);
            return column;
        }

        internal static VisualElement Spacer(VisualElement parent)
        {
            VisualElement spacer = El(parent, "ih-spacer");
            spacer.pickingMode = PickingMode.Ignore;
            return spacer;
        }

        internal static void SetShown(VisualElement element, bool shown)
        {
            DisplayStyle wanted = shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (element.style.display != wanted)
            {
                element.style.display = wanted;
            }
        }

        internal static bool HasFocus(VisualElement element)
        {
            return element.panel?.focusController?.focusedElement is VisualElement focused && (focused == element || element.Contains(focused));
        }

        internal static string CategoryClass(MapEditorSubcategory category) => "cat-" + category.ToString().ToLowerInvariant();

        internal static string HoldName(HoldStyle style) => (HoldAnimation.StateName(style) ?? style.ToString()).ToUpperInvariant();

        /// <summary>A row of choices, one on; <paramref name="tint"/> names a class for each (the hands' colours).</summary>
        internal VisualElement Segmented(VisualElement parent, string[] labels, Func<int> get, Action<int> set, string[] tint = null, string extra = null)
        {
            VisualElement row = El(parent, "ih-seg", extra);
            List<Label> items = new();
            for (int i = 0; i < labels.Length; i++)
            {
                int index = i;
                Label item = Btn(row, labels[i], () => set(index), "ih-seg__item", tint != null ? tint[i] : null);
                items.Add(item);
            }

            Refreshers.Add(() =>
            {
                int value = get();
                for (int i = 0; i < items.Count; i++)
                {
                    items[i].EnableInClassList("is-on", i == value);
                }
            });
            return row;
        }

        /// <summary>
        /// A number box whose letter, coloured by <paramref name="axis"/>, scrubs the value when dragged sideways (<see cref="ViewerScrub"/>),
        /// or <paramref name="handle"/> does (a caption beside a box with no letter). A scrub is one undo step: of
        /// <paramref name="edit"/>, else of what <see cref="ScrubEdits"/> gives.
        /// </summary>
        internal FloatField Number(VisualElement parent, string letter, string axis, Func<float> get, Action<float> set, string format,
            VisualElement handle = null, ViewerScrubEdit edit = null)
        {
            // The letter is a plain label in the field's label's place, so the runtime's own drag of a field's label (a value each
            // frame, no undo grouping, no Esc) never starts.
            FloatField field = new(string.Empty) { formatString = format };
            field.AddToClassList("ih-num");
            field.AddToClassList(axis);
            if (!string.IsNullOrEmpty(letter))
            {
                Label label = new(letter);
                label.AddToClassList("unity-base-field__label");
                field.Insert(0, label);
                handle ??= label;
            }

            if (handle != null)
            {
                _ = new ViewerScrub(handle, get, set, format, () => edit ?? ScrubEdits?.Invoke(), field.Blur);
            }

            // Typed text waits for Enter or for the box to lose the keyboard: typing 530 must not apply 5 and 53 on the way (each
            // an undo step, a jump of the item, an arm turned). A scrub of the letter applies as it goes; Escape puts the box back.
            bool typed = false;
            field.RegisterValueChangedCallback(change =>
            {
                if (typed && HasFocus(field))
                {
                    return;
                }

                typed = false;
                set(change.newValue);
            });
            field.RegisterCallback<KeyDownEvent>(key =>
            {
                bool enter = key.keyCode == KeyCode.Return || key.keyCode == KeyCode.KeypadEnter || key.character == '\n' || key.character == '\r';
                bool escape = key.keyCode == KeyCode.Escape || key.character == '\u001b';
                if (enter || escape)
                {
                    if (escape)
                    {
                        typed = false;
                        field.SetValueWithoutNotify(get());
                    }

                    // The viewer's own keys (Enter fires or throws) skip this key: the box has just let go of the keyboard.
                    LeftTextFrame = Time.frameCount;
                    field.Blur();
                }
                else if (key.keyCode != KeyCode.Tab && HasFocus(field))
                {
                    typed = true;
                }
            }, TrickleDown.TrickleDown);
            field.RegisterCallback<FocusOutEvent>(_ =>
            {
                if (!typed)
                {
                    return;
                }

                typed = false;
                float value = field.value;
                if (!Mathf.Approximately(value, get()))
                {
                    set(value);
                }
            });
            parent.Add(field);
            Refreshers.Add(() =>
            {
                if (!HasFocus(field))
                {
                    float value = get();
                    if (!Mathf.Approximately(field.value, value))
                    {
                        field.SetValueWithoutNotify(value);
                    }
                }
            });
            return field;
        }
    }
}
