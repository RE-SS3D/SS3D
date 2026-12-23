using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.WardTakahashi
{
    internal static class WtPaint
    {
        private const int GlowSteps = 5;

        public static void Fill(Painter2D painter, float x, float y, float width, float height, Color colour)
        {
            painter.fillColor = colour;
            painter.BeginPath();
            Path(painter, x, y, width, height);
            painter.Fill();
        }

        public static void Frame(Painter2D painter, float x, float y, float width, float height, Color colour)
        {
            painter.strokeColor = colour;
            painter.lineWidth = 1f;
            painter.BeginPath();
            Path(painter, x, y, width, height);
            painter.Stroke();
        }

        /// <summary>The phosphor's glow around a lit block. Draw it before the block.</summary>
        public static void Glow(Painter2D painter, VisualElement element, Rect lit, Color colour)
        {
            for (int i = GlowSteps; i > 0; i--)
            {
                float strength = 0.035f * (GlowSteps + 1 - i);
                Fill(painter, lit.x - i, lit.y - i, lit.width + (i * 2f), lit.height + (i * 2f),
                    WtPalette.Faint(element, colour, strength));
            }
        }

        private static void Path(Painter2D painter, float x, float y, float width, float height)
        {
            painter.MoveTo(new Vector2(x, y));
            painter.LineTo(new Vector2(x + width, y));
            painter.LineTo(new Vector2(x + width, y + height));
            painter.LineTo(new Vector2(x, y + height));
            painter.ClosePath();
        }
    }
}
