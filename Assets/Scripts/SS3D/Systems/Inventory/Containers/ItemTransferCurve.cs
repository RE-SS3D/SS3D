using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// The scale of a held item coming out of storage or going into it, as a share of its own size: out of storage it grows
    /// from small with a little overshoot; going in it shrinks away just before the hand reaches the spot.
    /// </summary>
    public static class ItemTransferCurve
    {
        public const float GrowSeconds = 0.15f;
        public const float GrowFrom = 0.2f;
        public const float Overshoot = 1.06f;
        /// <summary>The last part of a reach, before contact, over which an item going away shrinks.</summary>
        public const float ShrinkSeconds = 0.12f;
        /// <summary>What an item shrinks to: nearly gone, but never a zero scale a renderer or physics could choke on.</summary>
        public const float ShrinkTo = 0.05f;
        private const float PeakAt = 0.7f;

        /// <summary><paramref name="seconds"/> after the item arrived in the hand.</summary>
        public static float Grow(float seconds)
        {
            float t = Mathf.Clamp01(seconds / GrowSeconds);
            if (t < PeakAt)
            {
                float u = t / PeakAt;
                return Mathf.Lerp(GrowFrom, Overshoot, 1f - ((1f - u) * (1f - u)));
            }

            return Mathf.SmoothStep(Overshoot, 1f, (t - PeakAt) / (1f - PeakAt));
        }

        /// <summary><paramref name="untilContact"/> seconds before the hand reaches the spot.</summary>
        public static float Shrink(float untilContact)
        {
            float t = Mathf.Clamp01(1f - (untilContact / ShrinkSeconds));
            return Mathf.Lerp(1f, ShrinkTo, t * t);
        }
    }
}
