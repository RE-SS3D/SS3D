#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
#pragma warning disable SS3D0014 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt N1)
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace SS3D.UI.MainHud.Vitals
{
    /// <summary>
    /// Textures the vitals icons build once from their art: the faint black glow under an icon (the bible's 4 px
    /// drop-shadow at 0.55, which USS has no filter for) and /tg/'s red and grey checker through a disabled part's mask.
    /// Each is made the first time it is needed and kept for the session, a few small textures in all.
    /// </summary>
    public static class VitalsTextures
    {
        /// <summary>Texels per face px: the face is drawn half again its size, so two keep the textures sharp.</summary>
        private const int TexelsPerPx = 2;

        /// <summary>Three box passes this wide are about the drop-shadow's 4 px blur (σ near 2 face px).</summary>
        private const int BlurRadius = 3;

        private const int BlurPasses = 3;
        private const float GlowAlpha = 0.55f;

        /// <summary>The checker's squares, in face px (the bible's 4 px tile of four).</summary>
        private const int CheckerSquarePx = 2;

        private static readonly Dictionary<Texture, Texture2D> Glows = new();
        private static readonly Dictionary<Texture, Texture2D> Checkers = new();

        /// <summary>The texture behind a style's background image, whether it was imported as a texture or a sprite.</summary>
        public static Texture2D Source(VisualElement element)
        {
            Background background = element.resolvedStyle.backgroundImage;
            if (background.texture != null)
            {
                return background.texture;
            }

            return background.sprite != null ? background.sprite.texture : null;
        }

        /// <summary>
        /// A black copy of <paramref name="art"/>'s shape, blurred, drawn <paramref name="artSize"/> face px with
        /// <paramref name="pad"/> px of room on every side for the blur. Read back from the GPU, so the art need not be
        /// readable; null without a graphics device.
        /// </summary>
        public static Texture2D Glow(Texture art, Vector2 artSize, float pad)
        {
            if (art == null)
            {
                return null;
            }

            if (Glows.TryGetValue(art, out Texture2D cached))
            {
                return cached;
            }

            Texture2D glow = null;
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
            {
                int width = Mathf.CeilToInt(artSize.x * TexelsPerPx);
                int height = Mathf.CeilToInt(artSize.y * TexelsPerPx);
                int margin = Mathf.CeilToInt(pad * TexelsPerPx);
                float[] shape = Pad(ReadAlpha(art, width, height), width, height, margin);
                int paddedWidth = width + (2 * margin);
                int paddedHeight = height + (2 * margin);
                for (int i = 0; i < BlurPasses; i++)
                {
                    BoxBlur(shape, paddedWidth, paddedHeight, BlurRadius);
                }

                var pixels = new Color32[shape.Length];
                for (int i = 0; i < shape.Length; i++)
                {
                    pixels[i] = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(Mathf.Clamp01(shape[i] * GlowAlpha) * 255f));
                }

                glow = Make(paddedWidth, paddedHeight, pixels);
            }

            Glows[art] = glow;
            return glow;
        }

        /// <summary>
        /// /tg/'s disabled limb: <paramref name="red"/> and <paramref name="grey"/> squares through <paramref name="mask"/>'s
        /// alpha, drawn <paramref name="size"/> face px. The mask must be readable (the Harm layers are, for the scanner's
        /// hit test); null if it is not.
        /// </summary>
        public static Texture2D Checker(Texture2D mask, Vector2 size, Color red, Color grey)
        {
            if (mask == null || !mask.isReadable)
            {
                return null;
            }

            if (Checkers.TryGetValue(mask, out Texture2D cached))
            {
                return cached;
            }

            int width = Mathf.CeilToInt(size.x * TexelsPerPx);
            int height = Mathf.CeilToInt(size.y * TexelsPerPx);
            float[] alpha = BoxDownsample(mask.GetPixels32(), mask.width, mask.height, width, height);
            const int square = CheckerSquarePx * TexelsPerPx;
            Color32 redSquare = red;
            Color32 greySquare = grey;
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                // Rows run bottom up; the squares count from the doll's top left, as the bible's tile does.
                int row = (height - 1 - y) / square;
                for (int x = 0; x < width; x++)
                {
                    Color32 colour = ((x / square) + row) % 2 == 1 ? redSquare : greySquare;
                    colour.a = (byte)Mathf.RoundToInt(alpha[(y * width) + x] * 255f);
                    pixels[(y * width) + x] = colour;
                }
            }

            Texture2D checker = Make(width, height, pixels);
            Checkers[mask] = checker;
            return checker;
        }

        /// <summary>The art's alpha at <paramref name="width"/> × <paramref name="height"/>, halved on the GPU until close, then read back.</summary>
        private static float[] ReadAlpha(Texture art, int width, int height)
        {
            RenderTexture previous = RenderTexture.active;
            Texture current = art;
            RenderTexture step = null;
            int stepWidth = art.width;
            int stepHeight = art.height;

            // Halving with bilinear filtering averages each 2 × 2, so the shape keeps its edges.
            while (stepWidth / 2 >= width && stepHeight / 2 >= height)
            {
                stepWidth /= 2;
                stepHeight /= 2;
                RenderTexture next = RenderTexture.GetTemporary(stepWidth, stepHeight, 0, RenderTextureFormat.ARGB32);
                next.filterMode = FilterMode.Bilinear;
                Graphics.Blit(current, next);
                if (step != null)
                {
                    RenderTexture.ReleaseTemporary(step);
                }

                step = next;
                current = next;
            }

            RenderTexture target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(current, target);
            if (step != null)
            {
                RenderTexture.ReleaseTemporary(step);
            }

            var readback = new Texture2D(width, height, TextureFormat.RGBA32, false);
            RenderTexture.active = target;
            readback.ReadPixels(new Rect(0f, 0f, width, height), 0, 0, false);
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);

            Color32[] pixels = readback.GetPixels32();
            Object.Destroy(readback);
            var alpha = new float[pixels.Length];
            for (int i = 0; i < pixels.Length; i++)
            {
                alpha[i] = pixels[i].a / 255f;
            }

            return alpha;
        }

        private static float[] Pad(float[] source, int width, int height, int margin)
        {
            int paddedWidth = width + (2 * margin);
            var padded = new float[paddedWidth * (height + (2 * margin))];
            for (int y = 0; y < height; y++)
            {
                System.Array.Copy(source, y * width, padded, ((y + margin) * paddedWidth) + margin, width);
            }

            return padded;
        }

        /// <summary>One box blur pass, across then down, in place.</summary>
        private static void BoxBlur(float[] values, int width, int height, int radius)
        {
            var line = new float[Mathf.Max(width, height)];
            float scale = 1f / ((2 * radius) + 1);
            for (int y = 0; y < height; y++)
            {
                int row = y * width;
                for (int x = 0; x < width; x++)
                {
                    float sum = 0f;
                    for (int k = -radius; k <= radius; k++)
                    {
                        int at = x + k;
                        sum += at >= 0 && at < width ? values[row + at] : 0f;
                    }

                    line[x] = sum * scale;
                }

                System.Array.Copy(line, 0, values, row, width);
            }

            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    float sum = 0f;
                    for (int k = -radius; k <= radius; k++)
                    {
                        int at = y + k;
                        sum += at >= 0 && at < height ? values[(at * width) + x] : 0f;
                    }

                    line[y] = sum * scale;
                }

                for (int y = 0; y < height; y++)
                {
                    values[(y * width) + x] = line[y];
                }
            }
        }

        /// <summary>Alpha averaged over each target texel's share of the source, so a 296 × 585 mask shrinks smoothly.</summary>
        private static float[] BoxDownsample(Color32[] source, int sourceWidth, int sourceHeight, int width, int height)
        {
            var alpha = new float[width * height];
            for (int y = 0; y < height; y++)
            {
                int y0 = y * sourceHeight / height;
                int y1 = Mathf.Max(y0 + 1, (y + 1) * sourceHeight / height);
                for (int x = 0; x < width; x++)
                {
                    int x0 = x * sourceWidth / width;
                    int x1 = Mathf.Max(x0 + 1, (x + 1) * sourceWidth / width);
                    int sum = 0;
                    for (int sy = y0; sy < y1; sy++)
                    {
                        for (int sx = x0; sx < x1; sx++)
                        {
                            sum += source[(sy * sourceWidth) + sx].a;
                        }
                    }

                    alpha[(y * width) + x] = sum / (255f * (y1 - y0) * (x1 - x0));
                }
            }

            return alpha;
        }

        private static Texture2D Make(int width, int height, Color32[] pixels)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }
}
