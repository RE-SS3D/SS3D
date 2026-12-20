using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// How high a liquid stands in a vessel of any shape, for how much of it there is: a jug with a shoulder and a neck is not a
    /// straight tube, so the same extra litre raises the surface less in the body than in the neck. Worked out once from the
    /// vessel's closed liquid mesh (the volume under a level plane is the cross-sections stacked) and kept as a short table.
    /// </summary>
    public static class LiquidProfile
    {
        // Slices the mesh is cut into to measure it.
        private const int Slices = 256;

        /// <summary>
        /// The height of the surface, as a fraction of the mesh's height from its lowest point, at each of
        /// <paramref name="samples"/> evenly spaced amounts of what the mesh holds, from empty to full (so the first is 0 and
        /// the last 1). The mesh is closed, its triangles wound outwards, and stands along y.
        /// </summary>
        public static float[] Build(Vector3[] vertices, int[] triangles, int samples)
        {
            samples = Mathf.Max(2, samples);
            float[] levels = new float[samples];
            float low = float.MaxValue;
            float high = float.MinValue;
            foreach (Vector3 vertex in vertices)
            {
                low = Mathf.Min(low, vertex.y);
                high = Mathf.Max(high, vertex.y);
            }

            float slice = (high - low) / Slices;
            if (slice <= 0f)
            {
                return Straight(samples);
            }

            // Volume up to the top of each slice; each slice measured at its middle, clear of the mesh's own rings.
            float[] volume = new float[Slices + 1];
            for (int i = 0; i < Slices; i++)
            {
                volume[i + 1] = volume[i] + (CrossSection(vertices, triangles, low + ((i + 0.5f) * slice)) * slice);
            }

            float total = volume[Slices];
            if (total <= 0f)
            {
                return Straight(samples);
            }

            int at = 0;
            for (int i = 0; i < samples; i++)
            {
                float want = total * i / (samples - 1);
                while (at < Slices - 1 && volume[at + 1] < want)
                {
                    at++;
                }

                float within = volume[at + 1] > volume[at] ? Mathf.Clamp01((want - volume[at]) / (volume[at + 1] - volume[at])) : 0f;
                levels[i] = (at + within) / Slices;
            }

            levels[0] = 0f;
            levels[samples - 1] = 1f;
            return levels;
        }

        /// <summary>The height fraction for <paramref name="fraction"/> of the volume, read off a table from <see cref="Build"/>; straight when there's no table.</summary>
        public static float HeightAt(float[] levels, float fraction)
        {
            fraction = Mathf.Clamp01(fraction);
            if (levels == null || levels.Length < 2)
            {
                return fraction;
            }

            float position = fraction * (levels.Length - 1);
            int lower = Mathf.Min((int)position, levels.Length - 2);
            return Mathf.Lerp(levels[lower], levels[lower + 1], position - lower);
        }

        /// <summary>The area of the mesh cut by the plane at height <paramref name="y"/>: the loops the plane leaves in its triangles, summed.</summary>
        public static float CrossSection(Vector3[] vertices, int[] triangles, float y)
        {
            float twiceArea = 0f;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 a = vertices[triangles[i]];
                Vector3 b = vertices[triangles[i + 1]];
                Vector3 c = vertices[triangles[i + 2]];
                bool aboveA = a.y > y;
                bool aboveB = b.y > y;
                bool aboveC = c.y > y;
                if (aboveA == aboveB && aboveB == aboveC)
                {
                    continue;
                }

                // Where the plane crosses the two edges that straddle it.
                Vector3 first = default;
                Vector3 second = default;
                int found = 0;
                Cross(a, b, aboveA != aboveB, y, ref found, ref first, ref second);
                Cross(b, c, aboveB != aboveC, y, ref found, ref first, ref second);
                Cross(c, a, aboveC != aboveA, y, ref found, ref first, ref second);
                if (found != 2)
                {
                    continue;
                }

                // Every segment runs the same way round the loop it belongs to: the outward normal, turned a quarter about y.
                Vector3 normal = Vector3.Cross(b - a, c - a);
                Vector3 round = new(normal.z, 0f, -normal.x);
                if (Vector3.Dot(second - first, round) < 0f)
                {
                    (first, second) = (second, first);
                }

                twiceArea += (first.x * second.z) - (second.x * first.z);
            }

            return Mathf.Abs(twiceArea) * 0.5f;
        }

        private static void Cross(Vector3 from, Vector3 to, bool straddles, float y, ref int found, ref Vector3 first, ref Vector3 second)
        {
            if (!straddles)
            {
                return;
            }

            Vector3 point = Vector3.Lerp(from, to, (y - from.y) / (to.y - from.y));
            if (found == 0)
            {
                first = point;
            }
            else
            {
                second = point;
            }

            found++;
        }

        private static float[] Straight(int samples)
        {
            float[] levels = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                levels[i] = (float)i / (samples - 1);
            }

            return levels;
        }
    }
}
