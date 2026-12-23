using SS3D.UI.MachineInterface.Components;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.WardTakahashi
{
    /// <summary>The Ward-Takahashi mark: a W over a T's stem, in a hexagon.</summary>
    [UxmlElement]
    public partial class WtLogo : VisualElement
    {
        public WtLogo()
        {
            AddToClassList("wt-logo");
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext context)
        {
            Rect area = contentRect;
            Color phosphor = WtPalette.For(this, StatusTone.Success);
            float w = area.width;
            float h = area.height;
            Painter2D painter = context.painter2D;
            painter.lineJoin = LineJoin.Miter;
            painter.strokeColor = phosphor;
            painter.lineWidth = Mathf.Max(1f, w / 18f);

            painter.BeginPath();
            painter.MoveTo(new Vector2(w * 0.5f, 1f));
            painter.LineTo(new Vector2(w - 1f, h * 0.26f));
            painter.LineTo(new Vector2(w - 1f, h * 0.74f));
            painter.LineTo(new Vector2(w * 0.5f, h - 1f));
            painter.LineTo(new Vector2(1f, h * 0.74f));
            painter.LineTo(new Vector2(1f, h * 0.26f));
            painter.ClosePath();
            painter.Stroke();

            painter.lineWidth = Mathf.Max(1.5f, w / 12f);
            painter.BeginPath();
            painter.MoveTo(new Vector2(w * 0.22f, h * 0.32f));
            painter.LineTo(new Vector2(w * 0.36f, h * 0.58f));
            painter.LineTo(new Vector2(w * 0.5f, h * 0.38f));
            painter.LineTo(new Vector2(w * 0.64f, h * 0.58f));
            painter.LineTo(new Vector2(w * 0.78f, h * 0.32f));
            painter.Stroke();

            painter.BeginPath();
            painter.MoveTo(new Vector2(w * 0.5f, h * 0.52f));
            painter.LineTo(new Vector2(w * 0.5f, h * 0.82f));
            painter.Stroke();
        }
    }
}
