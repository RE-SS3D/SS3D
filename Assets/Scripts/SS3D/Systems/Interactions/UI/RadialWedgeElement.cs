#pragma warning disable SS3D0014 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt N1)
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Interactions.UI
{
    /// <summary>
    /// The radial wheel's wedge: a band from just under the hub's edge to the rim, pointing straight up and
    /// <see cref="RadialWheelRules.Spread"/> degrees wide. The view turns it to the verb the pointer points at with the element's
    /// <c>rotate</c> style (the USS gives it the transition), so it paints once. Its colour comes from <c>--wedge-color</c>
    /// (the bible's wedge white); the shape is the bible's, filled with Painter2D where the web draws an SVG path.
    /// </summary>
    public sealed class RadialWedgeElement : VisualElement
    {
        private static readonly CustomStyleProperty<Color> WedgeColorProperty = new("--wedge-color");

        private Color _color = new(1f, 1f, 1f, 0.41f);
        private float _spread = RadialWheelRules.MaxSpread;

        public RadialWedgeElement()
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("radial-interaction-menu__wedge");
            generateVisualContent += Draw;
            RegisterCallback<CustomStyleResolvedEvent>(OnStyleResolved);
        }

        /// <summary>The band's width in degrees.</summary>
        public float Spread
        {
            get => _spread;
            set
            {
                if (Mathf.Approximately(_spread, value))
                {
                    return;
                }

                _spread = value;
                MarkDirtyRepaint();
            }
        }

        private void OnStyleResolved(CustomStyleResolvedEvent evt)
        {
            if (evt.customStyle.TryGetValue(WedgeColorProperty, out Color color))
            {
                _color = color;
                MarkDirtyRepaint();
            }
        }

        private void Draw(MeshGenerationContext context)
        {
            Rect rect = contentRect;
            float outer = Mathf.Min(rect.width, rect.height) * 0.5f;
            // The wedge starts 1 px under the hub's edge, like the disc's band, so no seam shows between them.
            float inner = RadialWheelRules.HubRadius - 1f;
            if (outer <= inner)
            {
                return;
            }

            Painter2D painter = context.painter2D;
            Vector2 centre = rect.center;
            // Painter2D measures angles from +x, clockwise (panel y points down), so straight up is -90.
            float from = -90f - (_spread * 0.5f);
            float to = -90f + (_spread * 0.5f);
            painter.fillColor = _color;
            painter.BeginPath();
            painter.Arc(centre, outer, Angle.Degrees(from), Angle.Degrees(to));
            painter.Arc(centre, inner, Angle.Degrees(to), Angle.Degrees(from), ArcDirection.CounterClockwise);
            painter.ClosePath();
            painter.Fill();
        }
    }
}
