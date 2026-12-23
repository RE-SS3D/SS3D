using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Components
{
    /// <summary>
    /// The soft dark shadow under an <see cref="InventorySlot"/>'s line: a 4 px line in this element's USS <c>color</c>, just
    /// inside its box, blurred 3 px. It is drawn as rings on top of each other, wide faint ones first, whose sum is that blur. A USS
    /// <c>filter: blur()</c> looks the same but renders every slot off screen and blurs it again on every frame, changed or
    /// not (2026-12-23: 0.2 ms of the main thread for the HUD's seven slots); this is drawn once.
    /// </summary>
    public sealed class SlotLineShadow : VisualElement
    {
        /// <summary>The blurred line's middle, from the box's edge: half the 4 px line.</summary>
        private const float Inset = 2f;

        /// <summary>
        /// How far each ring reaches either side of the line's middle, and its share of the colour's alpha, outermost first: laid over each other they make a 4 px
        /// line blurred with σ = 3 px, sampled every 1.2 px from its middle.
        /// </summary>
        private static readonly Vector2[] Rings =
        {
            new(9.6f, 0.0097f), new(8.4f, 0.0165f), new(7.2f, 0.035f), new(6f, 0.0635f),
            new(4.8f, 0.0977f), new(3.6f, 0.1253f), new(2.4f, 0.1267f), new(1.2f, 0.084f),
        };

        private float _radius;

        public SlotLineShadow()
        {
            AddToClassList("inventory-slot__line-shadow");
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        /// <summary>The slot's corner radius, which the line follows.</summary>
        public void SetRadius(float radius)
        {
            if (Mathf.Approximately(_radius, radius))
            {
                return;
            }

            _radius = radius;
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext context)
        {
            float width = layout.width - (2f * Inset);
            float height = layout.height - (2f * Inset);
            if (!(width > 0f) || !(height > 0f))
            {
                return;
            }

            Painter2D painter = context.painter2D;
            Rect line = new(Inset, Inset, width, height);
            float radius = Mathf.Max(0f, _radius - Inset);
            Color colour = resolvedStyle.color;
            float alpha = colour.a;
            foreach (Vector2 ring in Rings)
            {
                colour.a = alpha * ring.y;
                painter.fillColor = colour;
                painter.BeginPath();
                RoundedBox(painter, line, ring.x, radius);
                RoundedBox(painter, line, -ring.x, radius);

                // Filled between two boxes, not stroked: a stroke wider than its corner overlaps itself there.
                painter.Fill(FillRule.OddEven);
            }
        }

        /// <summary>Adds <paramref name="line"/> grown by <paramref name="by"/> on every side to the path, its corners with it.</summary>
        private static void RoundedBox(Painter2D painter, Rect line, float by, float radius)
        {
            Rect box = new(line.x - by, line.y - by, line.width + (2f * by), line.height + (2f * by));
            if (box.width <= 0f || box.height <= 0f)
            {
                return;
            }

            float corner = Mathf.Clamp(radius + by, 0.01f, Mathf.Min(box.width, box.height) * 0.5f);
            painter.MoveTo(new Vector2(box.xMin + corner, box.yMin));
            painter.ArcTo(new Vector2(box.xMax, box.yMin), new Vector2(box.xMax, box.yMax), corner);
            painter.ArcTo(new Vector2(box.xMax, box.yMax), new Vector2(box.xMin, box.yMax), corner);
            painter.ArcTo(new Vector2(box.xMin, box.yMax), new Vector2(box.xMin, box.yMin), corner);
            painter.ArcTo(new Vector2(box.xMin, box.yMin), new Vector2(box.xMax, box.yMin), corner);
            painter.ClosePath();
        }
    }
}
