using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Computers
{
    /// <summary>The colours of a device's light. /tg/ takes any that isn't dark; these stand in for its colour picker.</summary>
    public static class ComputerLightColours
    {
        private static readonly (string Name, Color Colour)[] Colours =
        {
            ("White", new Color32(0xff, 0xff, 0xff, 0xff)),
            ("Warm", new Color32(0xff, 0xd9, 0xa0, 0xff)),
            ("Red", new Color32(0xff, 0x6b, 0x6b, 0xff)),
            ("Green", new Color32(0x7d, 0xff, 0x8e, 0xff)),
            ("Blue", new Color32(0x7d, 0xb4, 0xff, 0xff)),
            ("Violet", new Color32(0xd0, 0x8b, 0xff, 0xff)),
        };

        public static IReadOnlyList<(string Name, Color Colour)> All => Colours;

        public static bool Has(int index) => index >= 0 && index < Colours.Length;

        public static Color At(int index) => Colours[Has(index) ? index : 0].Colour;
    }
}
