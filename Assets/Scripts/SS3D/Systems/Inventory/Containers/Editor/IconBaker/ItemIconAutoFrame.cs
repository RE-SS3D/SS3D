#if UNITY_EDITOR
using SS3D.Systems.Inventory.Items;
using SS3D.Utils;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Centring by what the icon shows, not by the bounds: render the item (studio, game look, the prefab's lens and
    /// rotation), find the pixels it covers and frame them. The bounds can be much larger than what draws (body parts
    /// carry far-off or hidden renderers), which leaves the default fit small and off-centre. A small silhouette is
    /// measured again closer up so its edges are precise.
    /// </summary>
    public static class ItemIconAutoFrame
    {
        /// <summary>The share of the icon the silhouette's longer side fills after a fit (a 6 % margin each side).</summary>
        public const float Fill = 0.88f;

        /// <summary>Probe renders are this many pixels wide.</summary>
        public const int ProbeSize = 256;

        /// <summary>Below this share of the icon, the silhouette is measured a second time, zoomed in on.</summary>
        private const float RefineBelow = 0.45f;

        /// <summary>A pixel counts as covered from this alpha up.</summary>
        private const byte CoveredAlpha = 24;

        /// <summary>
        /// The new framing: the silhouette centred, and with <paramref name="fit"/> zoomed so its longer side fills
        /// <see cref="Fill"/> of the icon (else <paramref name="current"/>'s zoom kept). Lens kept. Zoom rounds to 1 %,
        /// the offset to the drag grid. Null when nothing shows.
        /// </summary>
        public static IconFrame? Solve(Item prefab, bool wornForm, bool fit, IconFrame current)
        {
            IconFrame probe = new(1f, Vector2.zero, current.FieldOfView);
            if (!TryMeasure(prefab, wornForm, probe, out Rect silhouette, out _))
            {
                return null;
            }

            if (Mathf.Max(silhouette.width, silhouette.height) < RefineBelow)
            {
                IconFrame closer = Frame(silhouette, probe, true);
                if (TryMeasure(prefab, wornForm, closer, out Rect refined, out bool clipped) && !clipped)
                {
                    silhouette = refined;
                }
            }

            return Frame(silhouette, current, fit);
        }

        /// <summary>
        /// The framing that centres <paramref name="silhouette"/> (in icon widths of the default fit, centred on the
        /// icon) and, with <paramref name="fit"/>, scales it to <see cref="Fill"/>.
        /// </summary>
        public static IconFrame Frame(Rect silhouette, IconFrame current, bool fit)
        {
            float extent = Mathf.Max(silhouette.width, silhouette.height, 1e-4f);
            float zoom = fit ? Mathf.Round(Mathf.Clamp(Fill / extent, IconFraming.MinZoom, IconFraming.MaxZoom) * 100f) / 100f : current.Zoom;
            Vector2 offset = ItemIconCamera.SnapOffset(-zoom * silhouette.center);
            return new IconFrame(zoom, offset, current.FieldOfView);
        }

        /// <summary>
        /// The covered pixels' rectangle in <paramref name="pixels"/> (rows bottom to top), or false when nothing is
        /// covered.
        /// </summary>
        public static bool TryCoverage(Color32[] pixels, int width, int height, out RectInt covered)
        {
            int minX = width, minY = height, maxX = -1, maxY = -1;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    if (pixels[(y * width) + x].a < CoveredAlpha)
                    {
                        continue;
                    }

                    minX = Mathf.Min(minX, x);
                    maxX = Mathf.Max(maxX, x);
                    minY = Mathf.Min(minY, y);
                    maxY = Mathf.Max(maxY, y);
                }
            }

            covered = maxX < 0 ? default : new RectInt(minX, minY, maxX - minX + 1, maxY - minY + 1);
            return maxX >= 0;
        }

        /// <summary>
        /// A pixel rectangle of a render made with <paramref name="frame"/>, in icon widths of the default fit centred on
        /// the icon (undoing the frame's zoom and offset).
        /// </summary>
        public static Rect ToDefaultFit(RectInt pixels, int size, IconFrame frame)
        {
            Vector2 min = (new Vector2(pixels.xMin / (float)size, pixels.yMin / (float)size) - (Vector2.one * 0.5f) - frame.Offset) / frame.Zoom;
            Vector2 max = (new Vector2(pixels.xMax / (float)size, pixels.yMax / (float)size) - (Vector2.one * 0.5f) - frame.Offset) / frame.Zoom;
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private static bool TryMeasure(Item prefab, bool wornForm, IconFrame frame, out Rect silhouette, out bool clipped)
        {
            silhouette = default;
            clipped = false;
            Texture2D render = ItemIconStudio.Render(prefab, ProbeSize, wornForm, ItemIconLook.GameLook, 1, frame);
            if (render == null)
            {
                return false;
            }

            try
            {
                if (!TryCoverage(render.GetPixels32(), ProbeSize, ProbeSize, out RectInt covered))
                {
                    return false;
                }

                clipped = covered.xMin == 0 || covered.yMin == 0 || covered.xMax == ProbeSize || covered.yMax == ProbeSize;
                silhouette = ToDefaultFit(covered, ProbeSize, frame);
                return true;
            }
            finally
            {
                Object.DestroyImmediate(render);
            }
        }
    }
}
#endif
