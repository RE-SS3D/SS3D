using SS3D.UI.MachineInterface.Components;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Bindings
{
    /// <summary>A tone shown as one of a stylesheet's <c>--ok</c>, <c>--warn</c> and <c>--danger</c> classes.</summary>
    internal static class StatusToneClasses
    {
        private static readonly (StatusTone Tone, string Suffix)[] Tones =
        {
            (StatusTone.Success, "ok"),
            (StatusTone.Warning, "warn"),
            (StatusTone.Danger, "danger"),
        };

        /// <summary>Puts <paramref name="prefix"/> plus the tone's suffix on the element and takes the other tones off.</summary>
        public static void Set(VisualElement element, string prefix, StatusTone tone)
        {
            if (element == null)
            {
                return;
            }

            foreach ((StatusTone each, string suffix) in Tones)
            {
                element.EnableInClassList(prefix + suffix, each == tone);
            }
        }
    }
}
