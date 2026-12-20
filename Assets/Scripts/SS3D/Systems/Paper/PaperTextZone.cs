#pragma warning disable SS3D0014 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt N1)
using System;
using SS3D.Systems.Inputs;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Paper
{
    /// <summary>
    /// The page window's writing area (<see cref="PaperEditorView"/>): a dashed outline in the ink, a tab on its left
    /// to move it, a corner to resize it, and the text field itself. It holds where the box sits on the page, in page
    /// units, and keeps it on the page; the view turns what's typed into a draft edit.
    /// </summary>
    internal sealed class PaperTextZone
    {
        private const float GripSize = 18f;

        private enum BoxDrag
        {
            None,
            Move,
            Resize,
        }

        private readonly NetworkedCanvas _canvas;
        private readonly CanvasEditorContext _context;
        private readonly Func<float> _scale;

        private BoxDrag _boxDrag;
        private Vector2 _boxDragOrigin;
        private RectInt _boxDragStartRect;

        public PaperTextZone(NetworkedCanvas canvas, CanvasEditorContext context, Func<float> scale, InputTextEntryScope textScope)
        {
            _canvas = canvas;
            _context = context;
            _scale = scale;
            Build(textScope);
        }

        /// <summary>The outline, holding the field and the grips.</summary>
        public VisualElement Root { get; private set; }

        public TextField Field { get; private set; }

        /// <summary>Where the box is on the page, in page units.</summary>
        public RectInt Box { get; private set; }

        /// <summary>Whether the box is up on the page.</summary>
        public bool IsOpen => Root.parent != null;

        /// <summary>Moves the box to <paramref name="box"/> (kept on the page), empty.</summary>
        public void Open(RectInt box)
        {
            Box = Clamp(box);
            Place();
            Field.SetValueWithoutNotify(string.Empty);
        }

        private void Build(InputTextEntryScope textScope)
        {
            Root = new PaperDashedBox((Color)_context.Utensil.Ink) { name = "paper-editor-text-zone" };
            Root.style.position = Position.Absolute;

            Field = new TextField { multiline = true, name = "paper-editor-text" };
            Field.maxLength = CanvasLimits.MaxCharsPerSide;
            Field.selectAllOnFocus = false;
            Field.selectAllOnMouseUp = false;
            PaperUiStyle.Fill(Field);
            // Zero every inset the field, its input and its text element bring, so typed text sits exactly where
            // the confirmed label will draw it: same box, same font, same size, top-left aligned.
            PaperUiStyle.NoInsets(Field);
            VisualElement input = Field.Q(TextField.textInputUssName);
            if (input != null)
            {
                PaperUiStyle.NoInsets(input);
                input.style.backgroundColor = Color.clear;
                PaperUiStyle.Border(input, Color.clear, 0f);
                foreach (TextElement text in input.Query<TextElement>().ToList())
                {
                    PaperUiStyle.NoInsets(text);
                }
            }

            Field.style.unityFontDefinition = PaperFonts.Get(_context.Handwriting);
            Field.style.color = (Color)_context.Utensil.Ink;
            Field.style.fontSize = _context.Utensil.TextSize * _scale();
            Field.style.whiteSpace = WhiteSpace.Normal;
            Field.style.unityTextAlign = TextAnchor.UpperLeft;
            Field.RegisterCallback<FocusInEvent>(_ => textScope.Enter());
            Field.RegisterCallback<FocusOutEvent>(_ => textScope.Exit());
            Root.Add(Field);

            VisualElement move = Grip("paper-editor-move");
            move.style.left = -GripSize - 4;
            move.style.top = 0;
            move.style.height = GripSize * 2;
            move.style.justifyContent = Justify.Center;
            move.style.alignItems = Align.Center;
            for (int i = 0; i < 3; i++)
            {
                VisualElement bar = new() { pickingMode = PickingMode.Ignore };
                bar.style.width = GripSize - 8;
                bar.style.height = 2;
                bar.style.marginTop = 2;
                bar.style.marginBottom = 2;
                bar.style.backgroundColor = Color.white;
                move.Add(bar);
            }

            Root.Add(move);
            WireBoxDrag(move, BoxDrag.Move);

            VisualElement resize = Grip("paper-editor-resize");
            VisualElement corner = new() { pickingMode = PickingMode.Ignore };
            PaperUiStyle.Fill(corner);
            corner.generateVisualContent += DrawResizeCorner;
            resize.Add(corner);
            resize.style.right = -GripSize * 0.5f;
            resize.style.bottom = -GripSize * 0.5f;
            Root.Add(resize);
            WireBoxDrag(resize, BoxDrag.Resize);
        }

        private VisualElement Grip(string name)
        {
            VisualElement grip = new() { name = name };
            grip.style.position = Position.Absolute;
            grip.style.width = GripSize;
            grip.style.height = GripSize;
            grip.style.backgroundColor = (Color)_context.Utensil.Ink;
            PaperUiStyle.Radius(grip, 4f);
            return grip;
        }

        /// <summary>A small white wedge in the resize grip's bottom-right corner.</summary>
        private static void DrawResizeCorner(MeshGenerationContext context)
        {
            Rect rect = context.visualElement.contentRect;
            Painter2D painter = context.painter2D;
            painter.fillColor = Color.white;
            painter.BeginPath();
            painter.MoveTo(new Vector2(rect.xMax - 4f, rect.yMin + 5f));
            painter.LineTo(new Vector2(rect.xMax - 4f, rect.yMax - 4f));
            painter.LineTo(new Vector2(rect.xMin + 5f, rect.yMax - 4f));
            painter.ClosePath();
            painter.Fill();
        }

        private void WireBoxDrag(VisualElement grip, BoxDrag kind)
        {
            grip.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0)
                {
                    return;
                }

                _boxDrag = kind;
                _boxDragOrigin = evt.position;
                _boxDragStartRect = Box;
                grip.CapturePointer(evt.pointerId);
                evt.StopPropagation();
            });
            grip.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (_boxDrag != kind || !grip.HasPointerCapture(evt.pointerId))
                {
                    return;
                }

                Vector2 delta = ((Vector2)evt.position - _boxDragOrigin) / _scale();
                RectInt start = _boxDragStartRect;
                Box = kind == BoxDrag.Move
                    ? Clamp(new RectInt(start.x + (int)delta.x, start.y + (int)delta.y, start.width, start.height))
                    : Clamp(new RectInt(start.x, start.y, start.width + (int)delta.x, start.height + (int)delta.y));
                Place();
                evt.StopPropagation();
            });
            grip.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (grip.HasPointerCapture(evt.pointerId))
                {
                    grip.ReleasePointer(evt.pointerId);
                }

                _boxDrag = BoxDrag.None;
                Field.Focus();
                evt.StopPropagation();
            });
        }

        private RectInt Clamp(RectInt box)
        {
            int width = Mathf.Clamp(box.width, CanvasLimits.MinBoxSide, _canvas.PageWidth);
            int height = Mathf.Clamp(box.height, CanvasLimits.MinBoxSide, _canvas.PageHeight);
            int x = Mathf.Clamp(box.x, 0, _canvas.PageWidth - width);
            int y = Mathf.Clamp(box.y, 0, _canvas.PageHeight - height);
            return new RectInt(x, y, width, height);
        }

        private void Place()
        {
            float scale = _scale();
            Root.style.left = Box.x * scale;
            Root.style.top = Box.y * scale;
            Root.style.width = Box.width * scale;
            Root.style.height = Box.height * scale;
            Root.MarkDirtyRepaint();
        }
    }
}
