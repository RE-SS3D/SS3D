using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>The curves a get-up moves on: every one sets off and arrives at rest, with no corner at a key.</summary>
    internal static class GetUpCurve
    {
        /// <summary>A reach from rest to rest as a limb makes one (minimum jerk), 0 to 1 between <paramref name="from"/> and <paramref name="to"/>.</summary>
        public static float Reach(float from, float to, float time)
        {
            float t = Mathf.Clamp01((time - from) / Mathf.Max(1e-4f, to - from));
            return t * t * t * (10f + (t * ((6f * t) - 15f)));
        }

        /// <summary>The key <paramref name="time"/> is after; the last but one at most.</summary>
        public static int Segment(float[] times, int count, float time)
        {
            int i = 0;
            while (i < count - 2 && time >= times[i + 1])
            {
                i++;
            }

            return i;
        }

        /// <summary>A value through the keys that never passes one: a key that is a peak or a hold is met at rest.</summary>
        public static float Value(float[] times, float[] values, int count, float time)
        {
            int i = Segment(times, count, time);
            float span = Mathf.Max(1e-4f, times[i + 1] - times[i]);
            float t = Mathf.Clamp01((time - times[i]) / span);
            return Hermite(values[i], values[i + 1], Slope(times, values, count, i) * span, Slope(times, values, count, i + 1) * span, t);
        }

        /// <summary>A rotation through the keys. Neighbouring keys turn into each other the short way.</summary>
        public static Quaternion Rotation(float[] times, Quaternion[] values, int count, float time)
        {
            int i = Segment(times, count, time);
            float span = Mathf.Max(1e-4f, times[i + 1] - times[i]);
            float t = Mathf.Clamp01((time - times[i]) / span);
            Vector4 a = AsVector(values[i]);
            Vector4 b = Beside(values[i + 1], a);
            Vector4 before = i > 0 ? Beside(values[i - 1], a) : a;
            Vector4 after = i + 2 < count ? Beside(values[i + 2], b) : b;
            Vector4 leaving = i > 0 ? (b - before) * (span / Mathf.Max(1e-4f, times[i + 1] - times[i - 1])) : Vector4.zero;
            Vector4 arriving = i + 2 < count ? (after - a) * (span / Mathf.Max(1e-4f, times[i + 2] - times[i])) : Vector4.zero;
            float t2 = t * t;
            float t3 = t2 * t;
            Vector4 sum = (a * ((2f * t3) - (3f * t2) + 1f)) + (leaving * (t3 - (2f * t2) + t))
                + (b * ((3f * t2) - (2f * t3))) + (arriving * (t3 - t2));
            return new Quaternion(sum.x, sum.y, sum.z, sum.w).normalized;
        }

        private static float Hermite(float a, float b, float leaving, float arriving, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return (a * ((2f * t3) - (3f * t2) + 1f)) + (leaving * (t3 - (2f * t2) + t))
                + (b * ((3f * t2) - (2f * t3))) + (arriving * (t3 - t2));
        }

        // The harmonic mean of the slopes either side (Fritsch-Butland): zero where they turn, so no key is passed.
        private static float Slope(float[] times, float[] values, int count, int i)
        {
            if (i == 0 || i == count - 1)
            {
                return 0f;
            }

            float spanBefore = Mathf.Max(1e-4f, times[i] - times[i - 1]);
            float spanAfter = Mathf.Max(1e-4f, times[i + 1] - times[i]);
            float before = (values[i] - values[i - 1]) / spanBefore;
            float after = (values[i + 1] - values[i]) / spanAfter;
            if (before * after <= 0f)
            {
                return 0f;
            }

            float w1 = (2f * spanAfter) + spanBefore;
            float w2 = spanAfter + (2f * spanBefore);
            return (w1 + w2) / ((w1 / before) + (w2 / after));
        }

        private static Vector4 AsVector(Quaternion q) => new(q.x, q.y, q.z, q.w);

        private static Vector4 Beside(Quaternion q, Vector4 reference)
        {
            Vector4 v = AsVector(q);
            return Vector4.Dot(v, reference) < 0f ? -v : v;
        }
    }
}
