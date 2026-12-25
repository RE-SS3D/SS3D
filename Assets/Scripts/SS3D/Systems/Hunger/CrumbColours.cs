using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Hunger
{
    /// <summary>
    /// The colours crumbs of a food come in: those of its own icon, so new food needs nothing set up. A model's texture is no
    /// help, as items share one palette texture and a build can't read their meshes to know which part they use.
    /// </summary>
    public static class CrumbColours
    {
        // The icon is read back at this many pixels a side: plenty of colours, and next to nothing to read.
        private const int Side = 16;

        private const byte OpaqueFrom = 230;

        // The brightest channel of a pixel below this is outline or shadow, not food.
        private const byte DarkBelow = 50;

        // How far apart a pixel's channels are, of its brightest, for it to have a colour rather than be white or grey.
        private const float ColouredFrom = 0.2f;

        // Coloured pixels are the food, and the rest a wrapper, when they are at least this share.
        private const float WrappedFrom = 0.15f;

        // What the game's picture does to a colour (SS3D_GameplayVolumeProfile's ColorAdjustments): contrast -33, about middle
        // grey, then its tint, here in linear light.
        private const float Contrast = 0.67f;
        private const float MiddleGrey = 0.18f;
        private static readonly Vector3 Tint = new(0.858f, 0.745f, 0.878f);

        /// <summary>For food without an icon (no graphics to draw one): bread.</summary>
        public static readonly Color32 Plain = new(196, 148, 88, 255);

        /// <summary>The colours of <paramref name="icon"/>, one an opaque pixel, so a colour comes up as often as it shows. Never empty.</summary>
        public static Color32[] Of(Sprite icon)
        {
            if (icon == null || icon.texture == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                return new[] { Plain };
            }

            // Through the GPU, as an icon's texture need not be readable, and may be an atlas.
            Texture texture = icon.texture;
            Rect area = icon.packed && icon.packingMode == SpritePackingMode.Tight ? icon.rect : icon.textureRect;
            RenderTexture small = RenderTexture.GetTemporary(Side, Side, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture active = RenderTexture.active;
            Texture2D read = new(Side, Side, TextureFormat.RGBA32, false);
            try
            {
                Graphics.Blit(texture, small, new Vector2(area.width / texture.width, area.height / texture.height),
                    new Vector2(area.x / texture.width, area.y / texture.height));
                RenderTexture.active = small;
                read.ReadPixels(new Rect(0, 0, Side, Side), 0, 0, false);
                return Pick(read.GetPixels32());
            }
            finally
            {
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(small);
                Object.Destroy(read);
            }
        }

        /// <summary>
        /// What to draw an unlit crumb in for it to come out as <paramref name="colour"/> once the picture is graded, as nearly
        /// as that can be. Drawn as it is, a donk pocket's tan comes out a greyish pink.
        /// </summary>
        public static Color32 BeforeGrading(Color32 colour)
        {
            Color linear = ((Color)colour).linear;
            Color drawn = new(Ungrade(linear.r, Tint.x), Ungrade(linear.g, Tint.y), Ungrade(linear.b, Tint.z));

            // Brighter than can be drawn: dimmed as a whole, as cutting off its strongest channel alone would change its hue.
            float over = Mathf.Max(1f, drawn.maxColorComponent);
            return new Color(drawn.r / over, drawn.g / over, drawn.b / over).gamma;
        }

        private static float Ungrade(float channel, float tint) =>
            MiddleGrey * Mathf.Pow(channel / tint / MiddleGrey, 1f / Contrast);

        /// <summary>
        /// The food's pixels among an icon's: opaque, not outline unless the food is that dark all over, and not white or grey,
        /// as a donk pocket's wrapper is, unless the food has little other colour.
        /// </summary>
        public static Color32[] Pick(Color32[] pixels)
        {
            List<Color32> food = new();
            List<Color32> dark = new();
            List<Color32> coloured = new();
            foreach (Color32 pixel in pixels)
            {
                if (pixel.a >= OpaqueFrom)
                {
                    Color32 colour = new(pixel.r, pixel.g, pixel.b, 255);
                    int most = Mathf.Max(pixel.r, Mathf.Max(pixel.g, pixel.b));
                    int least = Mathf.Min(pixel.r, Mathf.Min(pixel.g, pixel.b));
                    (most < DarkBelow ? dark : food).Add(colour);
                    if (most >= DarkBelow && most - least >= most * ColouredFrom)
                    {
                        coloured.Add(colour);
                    }
                }
            }

            if (coloured.Count > 0 && coloured.Count >= food.Count * WrappedFrom)
            {
                return coloured.ToArray();
            }

            if (food.Count > 0)
            {
                return food.ToArray();
            }

            return dark.Count > 0 ? dark.ToArray() : new[] { Plain };
        }
    }
}
