#pragma warning disable SS3D0014 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt N1)
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Paper
{
    /// <summary>
    /// Builds UI Toolkit elements that draw <see cref="CanvasOp"/> edits, laid out in page units on a page element of
    /// the canvas' size. The offscreen <see cref="CanvasBaker"/> and the live editor both use it, so what you see
    /// while writing is exactly what gets drawn onto the page.
    /// </summary>
    public static class CanvasVisuals
    {
        /// <summary>A page element: <paramref name="width"/> × <paramref name="height"/> page units in the paper colour, scaled by <paramref name="scale"/> from its top-left.</summary>
        /// <param name="clip">Clip ink at the page's edge. Leave it off inside a parent that already clips: a clipping, scaled element inside another clip can draw nothing at all.</param>
        public static VisualElement CreatePage(ushort width, ushort height, Color32 paper, float scale, bool clip = true)
        {
            VisualElement page = new() { name = "canvas-page", pickingMode = PickingMode.Ignore };
            page.style.position = Position.Absolute;
            page.style.left = 0;
            page.style.top = 0;
            page.style.width = width;
            page.style.height = height;
            page.style.backgroundColor = (Color)paper;
            page.style.overflow = clip ? Overflow.Hidden : Overflow.Visible;
            page.style.transformOrigin = new TransformOrigin(0, 0);
            page.style.scale = new Scale(new Vector2(scale, scale));
            return page;
        }

        /// <summary>Adds an element per edit, in order, so later ink sits on top.</summary>
        public static void AddOps(VisualElement page, IReadOnlyList<CanvasOp> ops)
        {
            foreach (CanvasOp op in ops)
            {
                VisualElement element = Create(op);
                if (element != null)
                {
                    page.Add(element);
                }
            }
        }

        public static VisualElement Create(CanvasOp op) => op.Kind switch
        {
            CanvasOpKind.Text => CreateText(op),
            CanvasOpKind.Stroke or CanvasOpKind.Line => new StrokeElement(op),
            CanvasOpKind.Stamp => CreateStamp(op),
            _ => null,
        };

        private static VisualElement CreateText(CanvasOp op)
        {
            Label label = new(op.Text) { enableRichText = false, pickingMode = PickingMode.Ignore };
            Style(label, op.X, op.Y, op.Width, op.Height);
            label.style.fontSize = op.Size;
            label.style.color = (Color)op.Color;
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.overflow = Overflow.Hidden;
            label.style.unityTextAlign = TextAnchor.UpperLeft;
            label.style.unityFontDefinition = PaperFonts.Get(op.Font);
            label.style.paddingLeft = 0;
            label.style.paddingRight = 0;
            label.style.paddingTop = 0;
            label.style.paddingBottom = 0;
            label.style.marginLeft = 0;
            label.style.marginTop = 0;
            return label;
        }

        /// <summary>
        /// A stamp's mark in the stamp's ink, turned to the stamp's angle and a little faded, as ink from a rubber
        /// stamp is: its picture (white art, tinted), or, for a stamp with no picture, a box around its word.
        /// </summary>
        private static VisualElement CreateStamp(CanvasOp op)
        {
            if (!PaperSettings.Get().TryGetStamp(op.Stamp, out PaperStampEntry stamp))
            {
                return null;
            }

            Color ink = stamp.Ink;
            float width = stamp.Size.x;
            float height = stamp.Size.y;
            if (stamp.Image != null)
            {
                Image mark = new() { image = stamp.Image, scaleMode = ScaleMode.ScaleToFit, tintColor = ink, pickingMode = PickingMode.Ignore };
                Style(mark, op.X - (width * 0.5f), op.Y - (height * 0.5f), width, height);
                mark.style.rotate = new Rotate(op.Rotation);
                mark.style.opacity = 0.85f;
                return mark;
            }

            float border = Mathf.Max(4f, height * 0.07f);
            VisualElement box = new() { pickingMode = PickingMode.Ignore };
            Style(box, op.X - (width * 0.5f), op.Y - (height * 0.5f), width, height);
            box.style.flexDirection = FlexDirection.Row;
            box.style.justifyContent = Justify.Center;
            box.style.alignItems = Align.Center;
            box.style.borderLeftWidth = border;
            box.style.borderRightWidth = border;
            box.style.borderTopWidth = border;
            box.style.borderBottomWidth = border;
            box.style.borderLeftColor = ink;
            box.style.borderRightColor = ink;
            box.style.borderTopColor = ink;
            box.style.borderBottomColor = ink;
            float radius = height * 0.12f;
            box.style.borderTopLeftRadius = radius;
            box.style.borderTopRightRadius = radius;
            box.style.borderBottomLeftRadius = radius;
            box.style.borderBottomRightRadius = radius;
            box.style.rotate = new Rotate(op.Rotation);
            box.style.opacity = 0.82f;

            float inner = height - (border * 2f);
            float textWidth = width - (border * 2f) - (height * 0.2f);

            if (!string.IsNullOrEmpty(stamp.Label))
            {
                Label word = new(stamp.Label) { enableRichText = false, pickingMode = PickingMode.Ignore };
                // Courier-style faces are about 0.6 em per letter; fit the word across, but no taller than the box.
                float size = Mathf.Min(inner * 0.62f, textWidth / Mathf.Max(1, stamp.Label.Length * 0.62f));
                word.style.fontSize = size;
                word.style.color = ink;
                word.style.unityFontStyleAndWeight = FontStyle.Bold;
                word.style.unityTextAlign = TextAnchor.MiddleCenter;
                word.style.whiteSpace = WhiteSpace.NoWrap;
                word.style.paddingLeft = 0;
                word.style.paddingRight = 0;
                word.style.paddingTop = 0;
                word.style.paddingBottom = 0;
                word.style.marginLeft = 0;
                word.style.marginRight = 0;
                word.style.unityFontDefinition = PaperFonts.Get(PaperSettings.Get().PrintFont);
                box.Add(word);
            }

            return box;
        }

        private static void Style(VisualElement element, float x, float y, float width, float height)
        {
            element.style.position = Position.Absolute;
            element.style.left = x;
            element.style.top = y;
            element.style.width = width;
            element.style.height = height;
        }

        /// <summary>A freehand stroke or a straight line, drawn with round ends and joins.</summary>
        public sealed class StrokeElement : VisualElement
        {
            private readonly CanvasOp _op;

            public StrokeElement(CanvasOp op)
            {
                _op = op;
                pickingMode = PickingMode.Ignore;
                style.position = Position.Absolute;
                style.left = 0;
                style.top = 0;
                style.right = 0;
                style.bottom = 0;
                generateVisualContent += Draw;
            }

            private void Draw(MeshGenerationContext context)
            {
                if (_op.PointCount < 2)
                {
                    return;
                }

                Painter2D painter = context.painter2D;
                painter.lineWidth = _op.Size;
                painter.strokeColor = _op.Color;
                painter.lineCap = LineCap.Round;
                painter.lineJoin = LineJoin.Round;
                painter.BeginPath();
                painter.MoveTo(new Vector2(_op.Points[0], _op.Points[1]));
                for (int i = 2; i < _op.Points.Length; i += 2)
                {
                    painter.LineTo(new Vector2(_op.Points[i], _op.Points[i + 1]));
                }

                painter.Stroke();
            }
        }
    }
}
