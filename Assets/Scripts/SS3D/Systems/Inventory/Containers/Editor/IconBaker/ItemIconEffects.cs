#if UNITY_EDITOR
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// The studio's image effects, on pixel arrays (rows bottom to top, as Unity stores them). The geometry buffer holds,
    /// per pixel, the view-space normal (r, g, b; +z faces the camera) and the eye depth in world units (a; 0 is the
    /// background), from an orthographic camera whose pixels are <c>pixelSize</c> world units wide.
    /// </summary>
    public static class ItemIconEffects
    {
        private const int AmbientSamples = 16;
        private const float AmbientBias = 0.2f;

        /// <summary>From this size up, ambient occlusion is worked out at half resolution.</summary>
        private const int HalfResolutionFrom = 384;
        private const float AmbientScale = 2.5f;

        /// <summary>
        /// Screen-space ambient occlusion: per pixel, the share of nearby surface that rises in front of it within
        /// <paramref name="radius"/> world units, as a light factor (1 open, toward 0 occluded), blurred by depth. With a
        /// perspective camera, <paramref name="pixelSize"/> holds at <paramref name="referenceDepth"/> and scales with each
        /// pixel's depth; 0 means orthographic.
        /// </summary>
        public static float[] AmbientOcclusion(Color[] geometry, int width, int height, float pixelSize, float radius, float strength,
            float referenceDepth = 0f)
        {
            if (width < HalfResolutionFrom || height < HalfResolutionFrom || strength <= 0f || radius <= 0f || pixelSize <= 0f)
            {
                return AmbientOcclusionAt(geometry, width, height, pixelSize, radius, strength, referenceDepth);
            }

            // Occlusion is soft: work out every other pixel and spread it back by depth, four times cheaper.
            int halfWidth = width / 2, halfHeight = height / 2;
            Color[] half = new Color[halfWidth * halfHeight];
            for (int y = 0; y < halfHeight; y++)
            {
                for (int x = 0; x < halfWidth; x++)
                {
                    half[(y * halfWidth) + x] = geometry[(y * 2 * width) + (x * 2)];
                }
            }

            float[] low = AmbientOcclusionAt(half, halfWidth, halfHeight, pixelSize * 2f, radius, strength, referenceDepth);
            return Upsample(low, half, halfWidth, halfHeight, geometry, width, height, radius * 0.5f);
        }

        private static float[] AmbientOcclusionAt(Color[] geometry, int width, int height, float pixelSize, float radius, float strength,
            float referenceDepth)
        {
            float[] raw = new float[width * height];
            if (strength <= 0f || radius <= 0f || pixelSize <= 0f)
            {
                Fill(raw, 1f);
                return raw;
            }

            Vector2[] disk = Disk(AmbientSamples);
            float radiusPx = radius / pixelSize;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int i = (y * width) + x;
                    Color p = geometry[i];
                    if (p.a <= 0f)
                    {
                        raw[i] = 1f;
                        continue;
                    }

                    float size = referenceDepth > 0f ? pixelSize * p.a / referenceDepth : pixelSize;
                    float angle = 6.2831853f * InterleavedNoise(x, y);
                    float cos = Mathf.Cos(angle), sin = Mathf.Sin(angle);
                    float occlusion = 0f;
                    for (int s = 0; s < disk.Length; s++)
                    {
                        float reach = radiusPx * pixelSize / size;
                        float ox = ((disk[s].x * cos) - (disk[s].y * sin)) * reach;
                        float oy = ((disk[s].x * sin) + (disk[s].y * cos)) * reach;
                        int qx = x + Mathf.RoundToInt(ox), qy = y + Mathf.RoundToInt(oy);
                        if (qx < 0 || qy < 0 || qx >= width || qy >= height)
                        {
                            continue;
                        }

                        Color q = geometry[(qy * width) + qx];
                        if (q.a <= 0f)
                        {
                            continue;
                        }

                        Vector3 v = new((qx - x) * size, (qy - y) * size, p.a - q.a);
                        float lengthSq = v.sqrMagnitude;
                        if (lengthSq > radius * radius)
                        {
                            continue;
                        }

                        // Alchemy AO: surface rising along the normal occludes, nearer surface more (1 / distance).
                        float rise = (p.r * v.x) + (p.g * v.y) + (p.b * v.z) - (AmbientBias * Mathf.Sqrt(lengthSq));
                        occlusion += Mathf.Min(1f, Mathf.Max(0f, rise) * radius * AmbientScale / (lengthSq + (radius * radius * 0.0001f)));
                    }

                    raw[i] = Mathf.Clamp01(1f - (strength * occlusion / disk.Length));
                }
            }

            return BlurByDepth(raw, geometry, width, height, radius * 0.5f);
        }

        /// <summary>
        /// Line strength per pixel (0 or 1) where the surface folds (normals turn more than about 40°) or steps behind
        /// another by more than <paramref name="depthStep"/>, tested <paramref name="reach"/> pixels away, so lines come
        /// out about that wide. A depth step marks the far side only, a fold one side only, so each line is drawn once.
        /// </summary>
        public static float[] EdgeLines(Color[] geometry, int width, int height, float depthStep, int reach)
        {
            float[] lines = new float[width * height];
            reach = Mathf.Max(1, reach);
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    Color p = geometry[(y * width) + x];
                    if (p.a <= 0f)
                    {
                        continue;
                    }

                    bool line = false;
                    for (int n = 0; n < 4 && !line; n++)
                    {
                        int qx = x + (n == 0 ? reach : n == 1 ? -reach : 0);
                        int qy = y + (n == 2 ? reach : n == 3 ? -reach : 0);
                        if (qx < 0 || qy < 0 || qx >= width || qy >= height)
                        {
                            continue;
                        }

                        Color q = geometry[(qy * width) + qx];
                        if (q.a <= 0f)
                        {
                            continue;
                        }

                        bool behind = p.a - q.a > depthStep;
                        bool fold = n is 0 or 2 && ((p.r * q.r) + (p.g * q.g) + (p.b * q.b)) < 0.77f;
                        line = behind || fold;
                    }

                    lines[(y * width) + x] = line ? 1f : 0f;
                }
            }

            return lines;
        }

        /// <summary>Darkens each pixel's colour by its ambient factor and line strength; alpha is kept.</summary>
        public static void Shade(Color32[] pixels, float[] ambient, float[] lines, float lineStrength)
        {
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a == 0)
                {
                    continue;
                }

                float factor = (ambient != null ? ambient[i] : 1f) * (1f - (lines != null ? lines[i] * lineStrength : 0f));
                Color32 c = pixels[i];
                pixels[i] = new Color32((byte)(c.r * factor), (byte)(c.g * factor), (byte)(c.b * factor), c.a);
            }
        }

        /// <summary>
        /// Draws <paramref name="color"/> on the background within <paramref name="widthPx"/> pixels of the coverage
        /// (alpha at least half), with an anti-aliased outer edge.
        /// </summary>
        public static void Outline(Color32[] pixels, int width, int height, float widthPx, Color32 color)
        {
            if (widthPx <= 0f)
            {
                return;
            }

            float[] distance = DistanceToCoverage(pixels, width, height);
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a >= 128)
                {
                    continue;
                }

                float coverage = Mathf.Clamp01(widthPx + 0.5f - distance[i]);
                if (coverage <= 0f)
                {
                    continue;
                }

                byte alpha = (byte)Mathf.Max(pixels[i].a, Mathf.RoundToInt(coverage * 255f));
                pixels[i] = new Color32(color.r, color.g, color.b, alpha);
            }
        }

        /// <summary>
        /// Unsharp mask: each covered pixel pushed away from its neighbours' average (by <paramref name="amount"/>),
        /// the average taken over covered neighbours only, so the transparent background bleeds nothing in.
        /// </summary>
        public static Color32[] Sharpen(Color32[] pixels, int width, int height, float amount)
        {
            Color32[] result = (Color32[])pixels.Clone();
            if (amount <= 0f)
            {
                return result;
            }

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int i = (y * width) + x;
                    Color32 c = pixels[i];
                    if (c.a == 0)
                    {
                        continue;
                    }

                    float r = 0f, g = 0f, b = 0f, weight = 0f;
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int qx = x + dx, qy = y + dy;
                            if (qx < 0 || qy < 0 || qx >= width || qy >= height)
                            {
                                continue;
                            }

                            Color32 q = pixels[(qy * width) + qx];
                            float w = (dx == 0 ? 2f : 1f) * (dy == 0 ? 2f : 1f) * (q.a / 255f);
                            r += q.r * w;
                            g += q.g * w;
                            b += q.b * w;
                            weight += w;
                        }
                    }

                    if (weight <= 0f)
                    {
                        continue;
                    }

                    result[i] = new Color32(
                        Sharpened(c.r, r / weight, amount),
                        Sharpened(c.g, g / weight, amount),
                        Sharpened(c.b, b / weight, amount),
                        c.a);
                }
            }

            return result;
        }

        /// <summary>Points spread evenly over the unit disk (a golden-angle spiral).</summary>
        public static Vector2[] Disk(int count)
        {
            Vector2[] points = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                float r = Mathf.Sqrt((i + 0.5f) / count);
                float a = i * 2.3999632f;
                points[i] = new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
            }

            return points;
        }

        private static byte Sharpened(byte value, float average, float amount) =>
            (byte)Mathf.Clamp(Mathf.RoundToInt(value + (amount * (value - average))), 0, 255);

        /// <summary>Per-pixel noise in [0, 1) that tiles without visible pattern (Jimenez's interleaved gradient noise).</summary>
        private static float InterleavedNoise(int x, int y)
        {
            float f = (0.06711056f * x) + (0.00583715f * y);
            float g = 52.9829189f * (f - Mathf.Floor(f));
            return g - Mathf.Floor(g);
        }

        /// <summary>
        /// Spreads a half-resolution factor back to full size: a bilinear blend of the four nearest half pixels, each
        /// counted only where its depth is close to the full pixel's, so occlusion doesn't bleed across a silhouette.
        /// </summary>
        private static float[] Upsample(float[] low, Color[] half, int halfWidth, int halfHeight, Color[] geometry, int width, int height,
            float depthTolerance)
        {
            float[] result = new float[width * height];
            for (int y = 0; y < height; y++)
            {
                float fy = Mathf.Clamp(((y + 0.5f) * 0.5f) - 0.5f, 0f, halfHeight - 1);
                int y0 = (int)fy, y1 = Mathf.Min(y0 + 1, halfHeight - 1);
                float ty = fy - y0;
                for (int x = 0; x < width; x++)
                {
                    int i = (y * width) + x;
                    float depth = geometry[i].a;
                    if (depth <= 0f)
                    {
                        result[i] = 1f;
                        continue;
                    }

                    float fx = Mathf.Clamp(((x + 0.5f) * 0.5f) - 0.5f, 0f, halfWidth - 1);
                    int x0 = (int)fx, x1 = Mathf.Min(x0 + 1, halfWidth - 1);
                    float tx = fx - x0;
                    float sum = 0f, weight = 0f;
                    Accumulate((y0 * halfWidth) + x0, (1f - tx) * (1f - ty));
                    Accumulate((y0 * halfWidth) + x1, tx * (1f - ty));
                    Accumulate((y1 * halfWidth) + x0, (1f - tx) * ty);
                    Accumulate((y1 * halfWidth) + x1, tx * ty);
                    result[i] = weight > 1e-5f ? sum / weight : 1f;

                    void Accumulate(int q, float w)
                    {
                        float qDepth = half[q].a;
                        if (qDepth > 0f && Mathf.Abs(qDepth - depth) <= depthTolerance)
                        {
                            sum += low[q] * (w + 1e-4f);
                            weight += w + 1e-4f;
                        }
                    }
                }
            }

            return result;
        }

        /// <summary>A 5 × 5 average over covered neighbours at a similar depth.</summary>
        private static float[] BlurByDepth(float[] values, Color[] geometry, int width, int height, float depthTolerance)
        {
            float[] result = new float[values.Length];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int i = (y * width) + x;
                    float depth = geometry[i].a;
                    if (depth <= 0f)
                    {
                        result[i] = 1f;
                        continue;
                    }

                    float sum = 0f, weight = 0f;
                    for (int dy = -2; dy <= 2; dy++)
                    {
                        for (int dx = -2; dx <= 2; dx++)
                        {
                            int qx = x + dx, qy = y + dy;
                            if (qx < 0 || qy < 0 || qx >= width || qy >= height)
                            {
                                continue;
                            }

                            int q = (qy * width) + qx;
                            float qDepth = geometry[q].a;
                            if (qDepth <= 0f || Mathf.Abs(qDepth - depth) > depthTolerance)
                            {
                                continue;
                            }

                            sum += values[q];
                            weight += 1f;
                        }
                    }

                    result[i] = weight > 0f ? sum / weight : values[i];
                }
            }

            return result;
        }

        /// <summary>Distance in pixels from each pixel to the nearest covered one (a two-pass 3-4 chamfer, ÷ 3).</summary>
        private static float[] DistanceToCoverage(Color32[] pixels, int width, int height)
        {
            const int Straight = 3, Diagonal = 4, Far = int.MaxValue / 4;
            int[] d = new int[pixels.Length];
            for (int i = 0; i < d.Length; i++)
            {
                d[i] = pixels[i].a >= 128 ? 0 : Far;
            }

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int i = (y * width) + x;
                    if (x > 0) d[i] = Mathf.Min(d[i], d[i - 1] + Straight);
                    if (y > 0) d[i] = Mathf.Min(d[i], d[i - width] + Straight);
                    if (x > 0 && y > 0) d[i] = Mathf.Min(d[i], d[i - width - 1] + Diagonal);
                    if (x < width - 1 && y > 0) d[i] = Mathf.Min(d[i], d[i - width + 1] + Diagonal);
                }
            }

            for (int y = height - 1; y >= 0; y--)
            {
                for (int x = width - 1; x >= 0; x--)
                {
                    int i = (y * width) + x;
                    if (x < width - 1) d[i] = Mathf.Min(d[i], d[i + 1] + Straight);
                    if (y < height - 1) d[i] = Mathf.Min(d[i], d[i + width] + Straight);
                    if (x < width - 1 && y < height - 1) d[i] = Mathf.Min(d[i], d[i + width + 1] + Diagonal);
                    if (x > 0 && y < height - 1) d[i] = Mathf.Min(d[i], d[i + width - 1] + Diagonal);
                }
            }

            float[] result = new float[d.Length];
            for (int i = 0; i < d.Length; i++)
            {
                result[i] = d[i] / 3f;
            }

            return result;
        }

        private static void Fill(float[] values, float value)
        {
            for (int i = 0; i < values.Length; i++)
            {
                values[i] = value;
            }
        }
    }
}
#endif
