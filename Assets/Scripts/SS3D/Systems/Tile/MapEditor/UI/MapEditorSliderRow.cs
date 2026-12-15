using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>A labelled slider with its value beside the label, for the editor's popovers (Camera).</summary>
    internal static class MapEditorSliderRow
    {
        public static void Add(VisualElement parent, string label, float value, float min, float max,
            string unit, Action<float> onChanged)
        {
            Add(parent, label, value, min, max, unit, onChanged, null);
        }

        /// <summary>
        /// A slider that moves by ratio rather than by step, so a range from 1 to 1000 is as fine at its low end as at its high
        /// end, with each value put through <paramref name="round"/> (straight rounding when null) before it is shown and given.
        /// Returns what shows a value set from elsewhere, without giving it back.
        /// </summary>
        public static Action<float> Add(VisualElement parent, string label, float value, float min, float max, string unit,
            Action<float> onChanged, Func<float, float> round)
        {
            bool byRatio = round != null && min > 0f;
            round ??= Mathf.Round;
            VisualElement row = new();
            row.AddToClassList("map-editor-slider-row");

            VisualElement header = new();
            header.style.flexDirection = FlexDirection.Row;
            header.style.justifyContent = Justify.SpaceBetween;

            Label labelElement = new(label);
            labelElement.AddToClassList("map-editor-slider-row__label");
            Label valueElement = new(FormatSliderValue(value, unit));
            valueElement.AddToClassList("map-editor-slider-row__value");

            header.Add(labelElement);
            header.Add(valueElement);

            Slider slider = byRatio ? new(Mathf.Log(min), Mathf.Log(max)) { value = Mathf.Log(value) } : new(min, max) { value = value };
            slider.AddToClassList("map-editor-slider-row__slider");
            slider.RegisterValueChangedCallback(evt =>
            {
                float picked = round(byRatio ? Mathf.Exp(evt.newValue) : evt.newValue);
                valueElement.text = FormatSliderValue(picked, unit);
                onChanged(picked);
            });

            row.Add(header);
            row.Add(slider);
            parent.Add(row);
            return shown =>
            {
                valueElement.text = FormatSliderValue(shown, unit);
                if (round(byRatio ? Mathf.Exp(slider.value) : slider.value) != shown)
                    slider.SetValueWithoutNotify(byRatio ? Mathf.Log(Mathf.Max(shown, min)) : shown);
            };
        }

        private static string FormatSliderValue(float value, string unit) => $"{Mathf.RoundToInt(value)}{unit}";
    }
}
