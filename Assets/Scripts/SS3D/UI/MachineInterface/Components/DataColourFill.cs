using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Components
{
    /// <summary>
    /// A box painted in a colour that is data, not theme: a reagent's own colour in a swatch or a vessel band. The USS still
    /// owns its size and corner radii; only the fill comes from C#, since no USS class can hold every reagent's colour
    /// (SS3D0014 is about theme colours, which come from the --ui-* tokens).
    /// </summary>
    public sealed class DataColourFill : VisualElement
    {
        private readonly Color _colour;

        public DataColourFill(Color colour)
        {
            _colour = colour;
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext context)
        {
            float w = layout.width;
            float h = layout.height;
            if (!(w > 0f) || !(h > 0f))
            {
                return;
            }

            float max = Mathf.Min(w, h) * 0.5f;
            float tl = Mathf.Clamp(resolvedStyle.borderTopLeftRadius, 0f, max);
            float tr = Mathf.Clamp(resolvedStyle.borderTopRightRadius, 0f, max);
            float br = Mathf.Clamp(resolvedStyle.borderBottomRightRadius, 0f, max);
            float bl = Mathf.Clamp(resolvedStyle.borderBottomLeftRadius, 0f, max);

            Painter2D painter = context.painter2D;
            painter.fillColor = _colour;
            painter.BeginPath();
            painter.MoveTo(new Vector2(tl, 0f));
            painter.LineTo(new Vector2(w - tr, 0f));
            Corner(painter, new Vector2(w, 0f), new Vector2(w, tr), tr);
            painter.LineTo(new Vector2(w, h - br));
            Corner(painter, new Vector2(w, h), new Vector2(w - br, h), br);
            painter.LineTo(new Vector2(bl, h));
            Corner(painter, new Vector2(0f, h), new Vector2(0f, h - bl), bl);
            painter.LineTo(new Vector2(0f, tl));
            Corner(painter, Vector2.zero, new Vector2(tl, 0f), tl);
            painter.ClosePath();
            painter.Fill();
        }

        private static void Corner(Painter2D painter, Vector2 corner, Vector2 end, float radius)
        {
            if (radius > 0f)
            {
                painter.ArcTo(corner, end, radius);
            }
            else
            {
                painter.LineTo(corner);
            }
        }
    }
}
