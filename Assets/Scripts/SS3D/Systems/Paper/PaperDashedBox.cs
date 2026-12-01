using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Paper
{
    /// <summary>A rectangle outlined in dashes (USS has no dotted border), tinted with the ink: the page window's text box and its preview.</summary>
    internal sealed class PaperDashedBox : VisualElement
    {
        private const float Dash = 9f;
        private const float Gap = 6f;

        private readonly Color _color;

        public PaperDashedBox(Color ink)
        {
            _color = new Color(ink.r, ink.g, ink.b, 0.85f);
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext context)
        {
            Rect rect = contentRect;
            if (rect.width < 2f || rect.height < 2f)
            {
                return;
            }

            Painter2D painter = context.painter2D;
            painter.lineWidth = 2f;
            painter.strokeColor = _color;
            painter.lineCap = LineCap.Butt;
            Vector2 a = new(rect.xMin, rect.yMin);
            Vector2 b = new(rect.xMax, rect.yMin);
            Vector2 c = new(rect.xMax, rect.yMax);
            Vector2 d = new(rect.xMin, rect.yMax);
            DashedLine(painter, a, b);
            DashedLine(painter, b, c);
            DashedLine(painter, c, d);
            DashedLine(painter, d, a);
        }

        private static void DashedLine(Painter2D painter, Vector2 from, Vector2 to)
        {
            float length = Vector2.Distance(from, to);
            Vector2 direction = (to - from) / Mathf.Max(0.001f, length);
            for (float at = 0f; at < length; at += Dash + Gap)
            {
                painter.BeginPath();
                painter.MoveTo(from + (direction * at));
                painter.LineTo(from + (direction * Mathf.Min(length, at + Dash)));
                painter.Stroke();
            }
        }
    }
}
