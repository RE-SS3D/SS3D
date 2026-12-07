#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Element factories for <see cref="ItemIconBakerWindow"/>: the UI bible's parts as <c>ItemIconBaker.uss</c> names
    /// them (<c>icon-baker__*</c>). Builds elements only; the window owns state.
    /// </summary>
    internal static class ItemIconBakerUi
    {
        public const string StyleSheetPath = "Assets/Content/Systems/UI/ItemIconBaker/ItemIconBaker.uss";

        public static Label Label(string text, string className)
        {
            Label label = new(text);
            label.AddToClassList(className);
            return label;
        }

        public static VisualElement Element(string className, string name = null)
        {
            VisualElement element = new() { name = name };
            element.AddToClassList(className);
            return element;
        }

        public static Button Button(string text, Action onClick, string tooltip = null, string extraClass = null)
        {
            Button button = new(onClick) { text = text, tooltip = tooltip };
            button.AddToClassList("icon-baker__button");
            if (extraClass != null)
            {
                button.AddToClassList(extraClass);
            }

            return button;
        }

        /// <summary>A square button holding one glyph (an SVG or PNG from <c>Assets/Art/Icons/</c>).</summary>
        public static Button GlyphButton(Texture2D png, VectorImage svg, Action onClick, string tooltip)
        {
            Button button = Button(string.Empty, onClick, tooltip, "icon-baker__button--icon");
            VisualElement glyph = Element("icon-baker__button-glyph");
            glyph.pickingMode = PickingMode.Ignore;
            if (svg != null)
            {
                glyph.style.backgroundImage = new StyleBackground(svg);
            }
            else if (png != null)
            {
                glyph.style.backgroundImage = new StyleBackground(png);
            }

            button.Add(glyph);
            return button;
        }

        /// <summary>A labelled section heading with a rule running to the plate's edge.</summary>
        public static VisualElement Section(string title)
        {
            VisualElement row = Element("icon-baker__section");
            row.Add(Label(title.ToUpperInvariant(), "icon-baker__section-label"));
            row.Add(Element("icon-baker__section-rule"));
            return row;
        }

        /// <summary>A labelled row: Disket caption on the left, <paramref name="content"/> filling the rest.</summary>
        public static VisualElement Row(string caption, VisualElement content)
        {
            VisualElement row = Element("icon-baker__row");
            if (caption != null)
            {
                row.Add(Label(caption.ToUpperInvariant(), "icon-baker__field-label"));
            }

            row.Add(content);
            return row;
        }

        /// <summary>A segmented choice: one tint per option, the chosen one with a white line.</summary>
        public static VisualElement Segments(IReadOnlyList<string> labels, int selected, Action<int> onPick,
            IReadOnlyList<string> tooltips = null)
        {
            VisualElement row = Element("icon-baker__segments");
            for (int i = 0; i < labels.Count; i++)
            {
                int index = i;
                Button segment = Button(labels[i], () => onPick(index), tooltips != null && i < tooltips.Count ? tooltips[i] : null,
                    "icon-baker__segment");
                segment.EnableInClassList("icon-baker__segment--on", i == selected);
                row.Add(segment);
            }

            return row;
        }

        public static Label Chip(string text, bool info = false)
        {
            Label chip = Label(text.ToUpperInvariant(), "icon-baker__chip");
            chip.EnableInClassList("icon-baker__chip--info", info);
            return chip;
        }

        /// <summary>A two-tone checkerboard, so a transparent icon's edges show. Caller destroys it.</summary>
        public static Texture2D Checker(int size, int square)
        {
            Texture2D texture = new(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            Color32 dark = new(34, 34, 33, 255);
            Color32 light = new(50, 50, 48, 255);
            Color32[] pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    pixels[(y * size) + x] = ((x / square) + (y / square)) % 2 == 0 ? dark : light;
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }
}
#endif
