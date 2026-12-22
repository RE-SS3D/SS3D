using SS3D.UI.MachineInterface.Components;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.WardTakahashi
{
    /// <summary>
    /// The Ward-Takahashi terminal's colours, for what is drawn in code. WardTakahashi.uss sets them on the drawn parts
    /// (<c>--wt-*</c>). The screen is one colour: only a fault is red.
    /// </summary>
    internal static class WtPalette
    {
        public static Color For(VisualElement element, StatusTone tone) =>
            Read(element, tone == StatusTone.Danger ? "--wt-red" : "--wt-phosphor");

        /// <summary>
        /// A faint shade of a colour, already mixed with the screen behind it. UI Toolkit blends in linear space, where a
        /// see-through colour over near-black comes out much brighter than drawn.
        /// </summary>
        public static Color Faint(VisualElement element, Color colour, float strength) =>
            Color.Lerp(Read(element, "--wt-back"), colour, strength);

        private static Color Read(VisualElement element, string name)
        {
            element.customStyle.TryGetValue(new CustomStyleProperty<Color>(name), out Color colour);
            return colour;
        }
    }
}
