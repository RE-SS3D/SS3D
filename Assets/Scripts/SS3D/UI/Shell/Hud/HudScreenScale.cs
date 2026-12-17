using System;
using UnityEngine;

namespace SS3D.UI.Shell.Hud
{
    /// <summary>
    /// One row of <see cref="HudSettings"/>' screen sizes: the in-round UI's scale on a screen this many pixels tall, under
    /// the player's UI Scale. The UI is designed at 1080p (1 there); without rows it stays at 1 everywhere.
    /// </summary>
    [Serializable]
    public struct HudScreenScale
    {
        public const float MinScale = 0.5f;
        public const float MaxScale = 2.5f;

        [Tooltip("The screen's height in pixels: 720, 1080, 1440, 2160…")]
        public int Height;

        [Tooltip("The in-round UI's scale on it (1 = as designed, at 1080p).")]
        [Range(MinScale, MaxScale)]
        public float Scale;

        public HudScreenScale(int height, float scale)
        {
            Height = height;
            Scale = scale;
        }

        /// <summary>
        /// The scale on a screen <paramref name="height"/> px tall: blended between the rows just under and over it, the
        /// nearest row's past either end, 1 without rows. Rows need not be in order; one with no height or scale is skipped.
        /// </summary>
        public static float For(HudScreenScale[] rows, float height)
        {
            if (rows == null || float.IsNaN(height) || height <= 0f)
            {
                return 1f;
            }

            bool hasBelow = false;
            bool hasAbove = false;
            HudScreenScale below = default;
            HudScreenScale above = default;
            foreach (HudScreenScale row in rows)
            {
                if (row.Height <= 0 || float.IsNaN(row.Scale) || row.Scale <= 0f)
                {
                    continue;
                }

                if (row.Height <= height && (!hasBelow || row.Height > below.Height))
                {
                    below = row;
                    hasBelow = true;
                }

                if (row.Height >= height && (!hasAbove || row.Height < above.Height))
                {
                    above = row;
                    hasAbove = true;
                }
            }

            float scale;
            if (hasBelow && hasAbove && above.Height != below.Height)
            {
                scale = Mathf.Lerp(below.Scale, above.Scale, (height - below.Height) / (above.Height - below.Height));
            }
            else if (hasAbove)
            {
                scale = above.Scale;
            }
            else if (hasBelow)
            {
                scale = below.Scale;
            }
            else
            {
                return 1f;
            }

            return Mathf.Clamp(scale, MinScale, MaxScale);
        }
    }
}
