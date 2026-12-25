#pragma warning disable SS3D0014 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt N1)
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.StoragePanel
{
    /// <summary>
    /// The triangle from a storage panel to the slot it came from (owner, 2026-12-14, after the original demo): its point
    /// stays on the slot and its 22 px base rides the panel's edge facing it (<see cref="StoragePanelPlacement.TryGetTetherBase"/>),
    /// so dragging the panel stretches it; in place it is the old 22 × 12 caret. A panel with no slot has it on its container in
    /// the world (<see cref="StoragePanelWorldTip"/>). A child of the panel, filled with Painter2D
    /// in <c>--tether-color</c>, the panel's edge colour (StoragePanel.uss), its alpha and all. Takes no pointer.
    /// </summary>
    public sealed class StoragePanelTether : VisualElement
    {
        private static readonly CustomStyleProperty<Color> TetherColorProperty = new("--tether-color");

        private Color _color = new(0f, 0f, 0f, 0.42f);
        private Vector2 _start;
        private Vector2 _end;
        private Vector2 _tip;

        public StoragePanelTether()
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("storage-panel__tether");
            style.display = DisplayStyle.None;
            generateVisualContent += Draw;
            RegisterCallback<CustomStyleResolvedEvent>(OnStyleResolved);
        }

        /// <summary>
        /// Points at <paramref name="point"/> from a panel of <paramref name="panelSize"/> (both in its border box), or
        /// hides while the point is on the panel. <paramref name="border"/> is the panel's left and top border: an
        /// absolute child is placed from inside it.
        /// </summary>
        public void PointAt(Vector2 panelSize, Vector2 point, Vector2 border)
        {
            if (!StoragePanelPlacement.TryGetTetherBase(panelSize, point, out Vector2 start, out Vector2 end))
            {
                Hide();
                return;
            }

            Vector2 min = Vector2.Min(Vector2.Min(start, end), point);
            Vector2 max = Vector2.Max(Vector2.Max(start, end), point);
            _start = start - min;
            _end = end - min;
            _tip = point - min;

            style.display = DisplayStyle.Flex;
            style.left = min.x - border.x;
            style.top = min.y - border.y;
            style.width = max.x - min.x;
            style.height = max.y - min.y;
            MarkDirtyRepaint();
        }

        public void Hide() => style.display = DisplayStyle.None;

        private void OnStyleResolved(CustomStyleResolvedEvent evt)
        {
            if (evt.customStyle.TryGetValue(TetherColorProperty, out Color color))
            {
                _color = color;
                MarkDirtyRepaint();
            }
        }

        private void Draw(MeshGenerationContext context)
        {
            Painter2D painter = context.painter2D;
            painter.fillColor = _color;
            painter.BeginPath();
            painter.MoveTo(_start);
            painter.LineTo(_end);
            painter.LineTo(_tip);
            painter.ClosePath();
            painter.Fill();
        }
    }
}
