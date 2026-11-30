using System;
using System.Collections.Generic;
using SS3D.Systems.Inputs;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Paper
{
    /// <summary>
    /// The page window: the sheet clipped to a clipboard, the side as written, your unconfirmed edits drawn live on
    /// top, and a toolbar with the tools your utensil allows. Text: a dashed box marks where you're writing (it starts
    /// filling the page inside the margins); drag on the page for a new box, drag the box's tab to move it and its
    /// corner to resize it. Draw: freehand. Line: straight lines (all a borg gets). Stamp: click to stamp, scroll to
    /// turn it. Undo only steps back through unconfirmed edits; Flip turns the sheet over. Confirm hands the drafts to
    /// <see cref="PaperEditorController"/>, which sends them; the server's answer comes back through
    /// <see cref="ShowRefusal"/> or <see cref="ClearDrafts"/>.
    /// </summary>
    public sealed class PaperEditorView : IUiSurface
    {
        private enum Tool
        {
            None,
            Text,
            Freehand,
            Line,
            Stamp,
        }

        private const float Margin = 80f;
        private const float MinPointSpacing = 4f;
        private const float FlipSeconds = 0.36f;
        private const float GripSize = 18f;

        private static readonly Color Backdrop = new(0f, 0f, 0f, 0.62f);
        private static readonly Color Wood = new(0.36f, 0.25f, 0.16f);
        private static readonly Color WoodEdge = new(0.24f, 0.16f, 0.10f);
        private static readonly Color Metal = new(0.64f, 0.66f, 0.68f);
        private static readonly Color MetalEdge = new(0.43f, 0.44f, 0.46f);
        private static readonly Color Panel = new(18 / 255f, 18 / 255f, 18 / 255f, 0.92f);
        private static readonly Color Text = new(242 / 255f, 242 / 255f, 240 / 255f);
        private static readonly Color TextDim = new(1f, 1f, 1f, 0.55f);
        private static readonly Color TextFaint = new(1f, 1f, 1f, 0.3f);
        private static readonly Color Ok = new(92 / 255f, 214 / 255f, 122 / 255f);
        private static readonly Color Warn = new(1f, 188 / 255f, 64 / 255f);
        private static readonly Color ButtonIdle = new(1f, 1f, 1f, 0.06f);
        private static readonly Color ButtonActive = new(1f, 1f, 1f, 0.14f);

        private readonly NetworkedCanvas _canvas;
        private readonly CanvasEditorContext _context;
        private readonly List<CanvasOp>[] _drafts;
        private readonly InputTextEntryScope _textScope = new();

        private VisualElement _root;
        private VisualElement _pageStack;
        private VisualElement _pageHost;
        private VisualElement _committedPage;
        private VisualElement _draftPage;
        private VisualElement _input;
        private VisualElement _textZone;
        private TextField _textField;
        private Label _status;
        private Label _sideLabel;
        private Label _hint;
        private readonly Dictionary<Tool, Button> _toolButtons = new();
        private Button _confirm;
        private readonly List<Button> _actions = new();

        private float _scale = 1f;
        private int _side;
        private Tool _tool;
        private RectInt _textBox;
        private readonly List<ushort> _stroke = new();
        private Vector2 _lineStart;
        private bool _pointerDown;
        private Vector2 _dragStart;
        private short _stampRotation;
        private VisualElement _livePreview;
        private bool _flipping;

        private enum BoxDrag
        {
            None,
            Move,
            Resize,
        }

        private BoxDrag _boxDrag;
        private Vector2 _boxDragOrigin;
        private RectInt _boxDragStartRect;

        public PaperEditorView(NetworkedCanvas canvas, CanvasEditorContext context)
        {
            _canvas = canvas;
            _context = context;
            _drafts = new List<CanvasOp>[canvas.SideCount];
            for (int i = 0; i < _drafts.Length; i++)
            {
                _drafts[i] = new List<CanvasOp>();
            }
        }

        /// <summary>The player pressed Confirm: bake this side's drafts.</summary>
        public event Action<int, IReadOnlyList<CanvasOp>> ConfirmRequested;

        public event Action CloseRequested;

        public NetworkedCanvas Canvas => _canvas;

        public bool HasDrafts
        {
            get
            {
                foreach (List<CanvasOp> draft in _drafts)
                {
                    if (draft.Count > 0)
                    {
                        return true;
                    }
                }

                return _textField != null && !string.IsNullOrWhiteSpace(_textField.value);
            }
        }

        public void Attach(VisualElement layerRoot)
        {
            _root = new VisualElement { name = "paper-editor" };
            Fill(_root);
            _root.style.backgroundColor = Backdrop;
            _root.style.flexDirection = FlexDirection.Row;
            _root.style.justifyContent = Justify.Center;
            _root.style.alignItems = Align.Center;
            _root.pickingMode = PickingMode.Position;

            float available = Mathf.Max(320f, ((Screen.height * 0.80f) / Mathf.Max(1f, ScreenScale(layerRoot))) - 76f);
            _scale = available / _canvas.PageHeight;

            _root.Add(BuildClipboard());
            _root.Add(BuildToolbar());
            layerRoot.Add(_root);

            ShowSide(0);
            SelectTool(FirstTool());
        }

        public void Detach()
        {
            _textScope.Exit();
            _root?.RemoveFromHierarchy();
            _root = null;
        }

        /// <summary>The server refused a Confirm: keep the drafts and say why.</summary>
        public void ShowRefusal(string reason)
        {
            SetStatus(string.IsNullOrEmpty(reason) ? "That didn't work." : reason);
            SetConfirmEnabled(true);
        }

        /// <summary>The server took a side's drafts: they're on the page now.</summary>
        public void ClearDrafts(int side)
        {
            if (side >= 0 && side < _drafts.Length)
            {
                _drafts[side].Clear();
            }

            SetStatus(string.Empty);
            SetConfirmEnabled(true);
            RebuildDraft();
        }

        /// <summary>The side's written edits changed (ours landed, or someone else wrote).</summary>
        public void RefreshCommitted(int side)
        {
            if (side == _side && !_flipping)
            {
                RebuildCommitted();
            }
        }

        // ---------------------------------------------------------------- layout

        /// <summary>The sheet on a clipboard: a wooden board, a metal clip over the top edge, a shadow under the page.</summary>
        private VisualElement BuildClipboard()
        {
            float pageWidth = _canvas.PageWidth * _scale;
            float pageHeight = _canvas.PageHeight * _scale;

            VisualElement board = new() { name = "paper-editor-board" };
            board.style.backgroundColor = Wood;
            Border(board, WoodEdge, 2f);
            Radius(board, 16f);
            board.style.paddingTop = 54;
            board.style.paddingBottom = 22;
            board.style.paddingLeft = 22;
            board.style.paddingRight = 22;

            _pageStack = new VisualElement { name = "paper-editor-sheet" };
            _pageStack.style.width = pageWidth;
            _pageStack.style.height = pageHeight;
            _pageStack.style.transformOrigin = new TransformOrigin(Length.Percent(50), Length.Percent(50));
            board.Add(_pageStack);

            VisualElement shadow = new() { name = "paper-editor-shadow", pickingMode = PickingMode.Ignore };
            shadow.style.position = Position.Absolute;
            shadow.style.left = 6;
            shadow.style.top = 8;
            shadow.style.width = pageWidth;
            shadow.style.height = pageHeight;
            shadow.style.backgroundColor = new Color(0f, 0f, 0f, 0.45f);
            _pageStack.Add(shadow);

            _pageHost = new VisualElement { name = "paper-editor-page" };
            _pageHost.style.position = Position.Absolute;
            _pageHost.style.left = 0;
            _pageHost.style.top = 0;
            _pageHost.style.width = pageWidth;
            _pageHost.style.height = pageHeight;
            // Square corners: a rounded clip needs the stencil, which the shell's panel draws as a solid block.
            _pageHost.style.overflow = Overflow.Hidden;
            _pageStack.Add(_pageHost);

            _input = new VisualElement { name = "paper-editor-input" };
            Fill(_input);
            _input.RegisterCallback<PointerDownEvent>(OnPointerDown);
            _input.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            _input.RegisterCallback<PointerUpEvent>(OnPointerUp);
            _input.RegisterCallback<WheelEvent>(OnWheel);

            // The clip sits over the page's top edge, so it's added after the sheet.
            VisualElement clip = new() { name = "paper-editor-clip", pickingMode = PickingMode.Ignore };
            clip.style.position = Position.Absolute;
            clip.style.top = 10;
            clip.style.left = 22 + (pageWidth * 0.5f) - 90;
            clip.style.width = 180;
            clip.style.height = 58;
            clip.style.backgroundColor = Metal;
            Border(clip, MetalEdge, 2f);
            Radius(clip, 9f);
            VisualElement clipBar = new() { pickingMode = PickingMode.Ignore };
            clipBar.style.position = Position.Absolute;
            clipBar.style.left = 14;
            clipBar.style.right = 14;
            clipBar.style.bottom = 9;
            clipBar.style.height = 8;
            clipBar.style.backgroundColor = MetalEdge;
            Radius(clipBar, 4f);
            clip.Add(clipBar);
            board.Add(clip);
            return board;
        }

        private VisualElement BuildToolbar()
        {
            VisualElement bar = new() { name = "paper-editor-toolbar" };
            bar.style.marginLeft = 18;
            bar.style.paddingLeft = 14;
            bar.style.paddingRight = 14;
            bar.style.paddingTop = 14;
            bar.style.paddingBottom = 14;
            bar.style.width = 200;
            bar.style.backgroundColor = Panel;
            Radius(bar, 9.55f);

            VisualElement header = new();
            header.style.flexDirection = FlexDirection.Row;
            header.style.justifyContent = Justify.SpaceBetween;
            header.style.alignItems = Align.Center;
            header.style.marginBottom = 10;
            Label title = new(_context.CanEdit ? "WRITING" : "READING");
            title.style.color = Text;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.letterSpacing = 2;
            header.Add(title);
            _sideLabel = new Label();
            _sideLabel.style.color = TextDim;
            _sideLabel.style.fontSize = 12;
            _sideLabel.style.paddingLeft = 6;
            _sideLabel.style.paddingRight = 6;
            _sideLabel.style.backgroundColor = ButtonIdle;
            Radius(_sideLabel, 4f);
            header.Add(_sideLabel);
            bar.Add(header);

            if (_context.CanEdit)
            {
                bar.Add(BuildInkRow());
                bar.Add(SectionLabel("TOOLS"));
                AddTool(bar, Tool.Text, "Write", WritingModes.Text);
                AddTool(bar, Tool.Freehand, "Draw", WritingModes.Freehand);
                AddTool(bar, Tool.Line, "Line", WritingModes.Line);
                AddTool(bar, Tool.Stamp, "Stamp", WritingModes.Stamp);
                _hint = new Label();
                _hint.style.color = TextFaint;
                _hint.style.fontSize = 11;
                _hint.style.whiteSpace = WhiteSpace.Normal;
                _hint.style.marginTop = 2;
                _hint.style.marginBottom = 6;
                bar.Add(_hint);
            }

            bar.Add(SectionLabel("PAGE"));
            if (_context.CanEdit)
            {
                _actions.Add(AddButton(bar, "Undo", Undo, ButtonIdle, Text));
            }

            if (_canvas.SideCount > 1)
            {
                _actions.Add(AddButton(bar, "Turn over", Flip, ButtonIdle, Text));
            }

            if (_context.CanEdit)
            {
                _confirm = AddButton(bar, "Confirm", Confirm, new Color(Ok.r, Ok.g, Ok.b, 0.85f), new Color(0.05f, 0.05f, 0.05f));
                _confirm.style.marginTop = 8;
                _confirm.style.unityFontStyleAndWeight = FontStyle.Bold;
                _actions.Add(_confirm);
            }

            _actions.Add(AddButton(bar, "Close", () => CloseRequested?.Invoke(), Color.clear, TextDim));

            _status = new Label { name = "paper-editor-status" };
            _status.style.whiteSpace = WhiteSpace.Normal;
            _status.style.color = Warn;
            _status.style.marginTop = 8;
            bar.Add(_status);
            return bar;
        }

        /// <summary>The utensil's ink and the writer's handwriting, written in it.</summary>
        private VisualElement BuildInkRow()
        {
            VisualElement row = new();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.marginBottom = 10;
            row.style.paddingLeft = 8;
            row.style.paddingRight = 8;
            row.style.paddingTop = 6;
            row.style.paddingBottom = 6;
            row.style.backgroundColor = new Color(0.957f, 0.945f, 0.91f);
            Radius(row, 6f);

            VisualElement swatch = new();
            swatch.style.width = 14;
            swatch.style.height = 14;
            swatch.style.marginRight = 8;
            swatch.style.backgroundColor = (Color)_context.Utensil.Ink;
            Radius(swatch, 7f);
            row.Add(swatch);

            bool writes = (_context.Utensil.Modes & WritingModes.Text) != 0;
            Label sample = new(writes ? "Your handwriting" : "Ink") { enableRichText = false };
            sample.style.color = (Color)_context.Utensil.Ink;
            sample.style.fontSize = 20;
            if (writes)
            {
                sample.style.unityFontDefinition = PaperFonts.Get(_context.Handwriting);
            }

            row.Add(sample);
            return row;
        }

        private static Label SectionLabel(string text)
        {
            Label label = new(text);
            label.style.color = TextFaint;
            label.style.fontSize = 11;
            label.style.letterSpacing = 1.5f;
            label.style.marginTop = 4;
            label.style.marginBottom = 4;
            return label;
        }

        private void AddTool(VisualElement bar, Tool tool, string label, WritingModes mode)
        {
            if ((_context.Utensil.Modes & mode) == 0)
            {
                return;
            }

            _toolButtons[tool] = AddButton(bar, label, () => SelectTool(tool), ButtonIdle, Text);
        }

        private static Button AddButton(VisualElement bar, string label, Action onClick, Color background, Color color)
        {
            Button button = new(onClick) { text = label };
            button.style.marginLeft = 0;
            button.style.marginRight = 0;
            button.style.marginTop = 0;
            button.style.marginBottom = 4;
            button.style.height = 32;
            button.style.backgroundColor = background;
            button.style.color = color;
            button.style.unityTextAlign = TextAnchor.MiddleLeft;
            button.style.paddingLeft = 12;
            Border(button, Color.clear, 0f);
            Radius(button, 6f);
            bar.Add(button);
            return button;
        }

        // ---------------------------------------------------------------- tools and sides

        private Tool FirstTool()
        {
            if (!_context.CanEdit)
            {
                return Tool.None;
            }

            WritingModes modes = _context.Utensil.Modes;
            if ((modes & WritingModes.Text) != 0)
            {
                return Tool.Text;
            }

            if ((modes & WritingModes.Freehand) != 0)
            {
                return Tool.Freehand;
            }

            if ((modes & WritingModes.Line) != 0)
            {
                return Tool.Line;
            }

            return (modes & WritingModes.Stamp) != 0 ? Tool.Stamp : Tool.None;
        }

        private void SelectTool(Tool tool)
        {
            CommitTextField();
            _tool = tool;
            foreach (KeyValuePair<Tool, Button> pair in _toolButtons)
            {
                bool active = pair.Key == tool;
                pair.Value.style.backgroundColor = active ? ButtonActive : ButtonIdle;
                pair.Value.style.borderLeftWidth = active ? 3 : 0;
                pair.Value.style.borderLeftColor = (Color)_context.Utensil.Ink;
                pair.Value.style.unityFontStyleAndWeight = active ? FontStyle.Bold : FontStyle.Normal;
            }

            if (_hint != null)
            {
                _hint.text = tool switch
                {
                    Tool.Text => "Type in the dashed box. Drag on the page for a new box; drag the tab to move it, the corner to resize.",
                    Tool.Freehand => "Drag to draw.",
                    Tool.Line => "Drag from one end to the other.",
                    Tool.Stamp => "Click to stamp. Scroll to turn it.",
                    _ => string.Empty,
                };
            }

            if (tool == Tool.Text)
            {
                OpenTextBox(DefaultBox());
            }

            ClearLivePreview();
        }

        private RectInt DefaultBox() =>
            new((int)Margin, (int)Margin, _canvas.PageWidth - (int)(Margin * 2), _canvas.PageHeight - (int)(Margin * 2));

        private void ShowSide(int side)
        {
            CommitTextField();
            _side = Mathf.Clamp(side, 0, _canvas.SideCount - 1);
            if (_sideLabel != null)
            {
                _sideLabel.text = _canvas.SideCount > 1 ? (_side == 0 ? "FRONT" : "BACK") : string.Empty;
            }

            RebuildCommitted();
            RebuildDraft();
            if (_tool == Tool.Text)
            {
                OpenTextBox(DefaultBox());
            }
        }

        /// <summary>Turns the sheet over: it narrows to its edge, the other side is put up, and it widens back.</summary>
        private void Flip()
        {
            if (_flipping || _canvas.SideCount < 2)
            {
                return;
            }

            CommitTextField();
            _flipping = true;
            SetActionsEnabled(false);
            float start = Time.unscaledTime;
            bool swapped = false;
            IVisualElementScheduledItem tick = null;
            tick = _pageStack.schedule.Execute(() =>
            {
                float t = Mathf.Clamp01((Time.unscaledTime - start) / FlipSeconds);
                if (!swapped && t >= 0.5f)
                {
                    swapped = true;
                    ShowSide((_side + 1) % _canvas.SideCount);
                }

                // Narrow to the edge and back, with a slight lift at the middle of the turn.
                float width = Mathf.Max(0.02f, Mathf.Abs(Mathf.Cos(t * Mathf.PI)));
                float lift = 1f + (0.04f * Mathf.Sin(t * Mathf.PI));
                _pageStack.style.scale = new Scale(new Vector3(width * lift, lift, 1f));
                if (t >= 1f)
                {
                    _pageStack.style.scale = new Scale(Vector3.one);
                    _flipping = false;
                    SetActionsEnabled(true);
                    tick?.Pause();
                }
            }).Every(16);
        }

        private void RebuildCommitted()
        {
            _committedPage?.RemoveFromHierarchy();
            _committedPage = CanvasVisuals.CreatePage(_canvas.PageWidth, _canvas.PageHeight, _canvas.PaperColor, _scale, clip: false);
            CanvasVisuals.AddOps(_committedPage, _canvas.GetOps(_side));
            _pageHost.Insert(0, _committedPage);
        }

        private void RebuildDraft()
        {
            _draftPage?.RemoveFromHierarchy();
            _draftPage = CanvasVisuals.CreatePage(_canvas.PageWidth, _canvas.PageHeight, Color.clear, _scale, clip: false);
            CanvasVisuals.AddOps(_draftPage, _drafts[_side]);
            int index = _committedPage != null ? _pageHost.IndexOf(_committedPage) + 1 : 0;
            _pageHost.Insert(index, _draftPage);
            if (_input.parent != _pageHost)
            {
                _pageHost.Add(_input);
            }
            else
            {
                _input.BringToFront();
            }

            _textZone?.BringToFront();
        }

        // ---------------------------------------------------------------- the text box

        private void OpenTextBox(RectInt box)
        {
            CommitTextField();
            _textBox = ClampBox(box);
            if (_textZone == null)
            {
                BuildTextZone();
            }

            PlaceTextZone();
            _textField.SetValueWithoutNotify(string.Empty);
            _pageHost.Add(_textZone);
            _textZone.BringToFront();
            _textField.schedule.Execute(() => _textField?.Focus());
        }

        /// <summary>The writing area: a dashed outline in the ink, a tab on its left to move it, a corner to resize it, and the field itself.</summary>
        private void BuildTextZone()
        {
            _textZone = new DashedBox((Color)_context.Utensil.Ink) { name = "paper-editor-text-zone" };
            _textZone.style.position = Position.Absolute;

            _textField = new TextField { multiline = true, name = "paper-editor-text" };
            _textField.maxLength = CanvasLimits.MaxCharsPerSide;
            _textField.selectAllOnFocus = false;
            _textField.selectAllOnMouseUp = false;
            Fill(_textField);
            // Zero every inset the field, its input and its text element bring, so typed text sits exactly where
            // the confirmed label will draw it: same box, same font, same size, top-left aligned.
            NoInsets(_textField);
            VisualElement input = _textField.Q(TextField.textInputUssName);
            if (input != null)
            {
                NoInsets(input);
                input.style.backgroundColor = Color.clear;
                Border(input, Color.clear, 0f);
                foreach (TextElement text in input.Query<TextElement>().ToList())
                {
                    NoInsets(text);
                }
            }

            _textField.style.unityFontDefinition = PaperFonts.Get(_context.Handwriting);
            _textField.style.color = (Color)_context.Utensil.Ink;
            _textField.style.fontSize = _context.Utensil.TextSize * _scale;
            _textField.style.whiteSpace = WhiteSpace.Normal;
            _textField.style.unityTextAlign = TextAnchor.UpperLeft;
            _textField.RegisterCallback<FocusInEvent>(_ => _textScope.Enter());
            _textField.RegisterCallback<FocusOutEvent>(_ => _textScope.Exit());
            _textZone.Add(_textField);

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

            _textZone.Add(move);
            WireBoxDrag(move, BoxDrag.Move);

            VisualElement resize = Grip("paper-editor-resize");
            VisualElement corner = new() { pickingMode = PickingMode.Ignore };
            Fill(corner);
            corner.generateVisualContent += DrawResizeCorner;
            resize.Add(corner);
            resize.style.right = -GripSize * 0.5f;
            resize.style.bottom = -GripSize * 0.5f;
            _textZone.Add(resize);
            WireBoxDrag(resize, BoxDrag.Resize);
        }

        private VisualElement Grip(string name)
        {
            VisualElement grip = new() { name = name };
            grip.style.position = Position.Absolute;
            grip.style.width = GripSize;
            grip.style.height = GripSize;
            grip.style.backgroundColor = (Color)_context.Utensil.Ink;
            Radius(grip, 4f);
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
                _boxDragStartRect = _textBox;
                grip.CapturePointer(evt.pointerId);
                evt.StopPropagation();
            });
            grip.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (_boxDrag != kind || !grip.HasPointerCapture(evt.pointerId))
                {
                    return;
                }

                Vector2 delta = ((Vector2)evt.position - _boxDragOrigin) / _scale;
                RectInt start = _boxDragStartRect;
                _textBox = kind == BoxDrag.Move
                    ? ClampBox(new RectInt(start.x + (int)delta.x, start.y + (int)delta.y, start.width, start.height))
                    : ClampBox(new RectInt(start.x, start.y, start.width + (int)delta.x, start.height + (int)delta.y));
                PlaceTextZone();
                evt.StopPropagation();
            });
            grip.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (grip.HasPointerCapture(evt.pointerId))
                {
                    grip.ReleasePointer(evt.pointerId);
                }

                _boxDrag = BoxDrag.None;
                _textField?.Focus();
                evt.StopPropagation();
            });
        }

        private RectInt ClampBox(RectInt box)
        {
            int width = Mathf.Clamp(box.width, CanvasLimits.MinBoxSide, _canvas.PageWidth);
            int height = Mathf.Clamp(box.height, CanvasLimits.MinBoxSide, _canvas.PageHeight);
            int x = Mathf.Clamp(box.x, 0, _canvas.PageWidth - width);
            int y = Mathf.Clamp(box.y, 0, _canvas.PageHeight - height);
            return new RectInt(x, y, width, height);
        }

        private void PlaceTextZone()
        {
            _textZone.style.left = _textBox.x * _scale;
            _textZone.style.top = _textBox.y * _scale;
            _textZone.style.width = _textBox.width * _scale;
            _textZone.style.height = _textBox.height * _scale;
            _textZone.MarkDirtyRepaint();
        }

        /// <summary>Turns what's typed in the open box into a draft text edit.</summary>
        private void CommitTextField()
        {
            if (_textField == null || _textZone == null || _textZone.parent == null)
            {
                return;
            }

            string text = CanvasEditRules.CleanText(_textField.value);
            if (!string.IsNullOrWhiteSpace(text))
            {
                _drafts[_side].Add(CanvasOp.TextBox(
                    (ushort)_textBox.x,
                    (ushort)_textBox.y,
                    (ushort)_textBox.width,
                    (ushort)_textBox.height,
                    text,
                    _context.Handwriting,
                    _context.Utensil.Ink,
                    _context.Utensil.TextSize));
            }

            _textField.SetValueWithoutNotify(string.Empty);
            _textZone.RemoveFromHierarchy();
            _textScope.Exit();
            RebuildDraft();
        }

        // ---------------------------------------------------------------- actions

        private void Undo()
        {
            if (_textField != null && _textZone?.parent != null && !string.IsNullOrEmpty(_textField.value))
            {
                _textField.value = string.Empty;
                return;
            }

            List<CanvasOp> draft = _drafts[_side];
            if (draft.Count > 0)
            {
                draft.RemoveAt(draft.Count - 1);
                RebuildDraft();
            }
        }

        private void Confirm()
        {
            CommitTextField();
            SetConfirmEnabled(false);
            SetStatus(string.Empty);
            if (_drafts[_side].Count == 0)
            {
                SetConfirmEnabled(true);
                SetStatus("Nothing to confirm on this side.");
            }
            else
            {
                ConfirmRequested?.Invoke(_side, _drafts[_side]);
            }

            if (_tool == Tool.Text)
            {
                OpenTextBox(_textBox);
            }
        }

        private void SetConfirmEnabled(bool enabled) => _confirm?.SetEnabled(enabled && !_flipping);

        private void SetActionsEnabled(bool enabled)
        {
            foreach (Button button in _actions)
            {
                button?.SetEnabled(enabled);
            }

            foreach (Button button in _toolButtons.Values)
            {
                button.SetEnabled(enabled);
            }

            _input.pickingMode = enabled ? PickingMode.Position : PickingMode.Ignore;
        }

        private void SetStatus(string text)
        {
            if (_status != null)
            {
                _status.text = text;
            }
        }

        // ---------------------------------------------------------------- drawing on the page

        private Vector2 ToPage(Vector2 local) => new(
            Mathf.Clamp(local.x / _scale, 0f, _canvas.PageWidth),
            Mathf.Clamp(local.y / _scale, 0f, _canvas.PageHeight));

        private void OnPointerDown(PointerDownEvent evt)
        {
            if (evt.button != 0 || !_context.CanEdit || _flipping)
            {
                return;
            }

            Vector2 point = ToPage(evt.localPosition);
            _pointerDown = true;
            _dragStart = point;
            _input.CapturePointer(evt.pointerId);
            switch (_tool)
            {
                case Tool.Freehand:
                    _stroke.Clear();
                    AddStrokePoint(point);
                    break;
                case Tool.Line:
                    _lineStart = point;
                    break;
                case Tool.Text:
                    CommitTextField();
                    break;
            }
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            Vector2 point = ToPage(evt.localPosition);
            if (_tool == Tool.Stamp)
            {
                ShowLivePreview(CanvasOp.StampAt(_context.Utensil.Stamp, (ushort)point.x, (ushort)point.y, _stampRotation));
                return;
            }

            if (!_pointerDown)
            {
                return;
            }

            switch (_tool)
            {
                case Tool.Freehand:
                    AddStrokePoint(point);
                    ShowLivePreview(CanvasOp.FreehandStroke(_stroke.ToArray(), _context.Utensil.Ink, _context.Utensil.StrokeWidth));
                    break;
                case Tool.Line:
                    ShowLivePreview(CanvasOp.StraightLine((ushort)_lineStart.x, (ushort)_lineStart.y, (ushort)point.x, (ushort)point.y, _context.Utensil.Ink, _context.Utensil.StrokeWidth));
                    break;
                case Tool.Text:
                    // The new box being dragged out, previewed with the same dashed outline.
                    ShowBoxPreview(_dragStart, point);
                    break;
            }
        }

        private void OnPointerUp(PointerUpEvent evt)
        {
            if (!_pointerDown || evt.button != 0)
            {
                return;
            }

            _pointerDown = false;
            _input.ReleasePointer(evt.pointerId);
            Vector2 point = ToPage(evt.localPosition);
            switch (_tool)
            {
                case Tool.Freehand:
                    AddStrokePoint(point);
                    if (_stroke.Count >= 4)
                    {
                        _drafts[_side].Add(CanvasOp.FreehandStroke(_stroke.ToArray(), _context.Utensil.Ink, _context.Utensil.StrokeWidth));
                    }

                    _stroke.Clear();
                    break;
                case Tool.Line:
                    if (Vector2.Distance(_lineStart, point) >= MinPointSpacing)
                    {
                        _drafts[_side].Add(CanvasOp.StraightLine((ushort)_lineStart.x, (ushort)_lineStart.y, (ushort)point.x, (ushort)point.y, _context.Utensil.Ink, _context.Utensil.StrokeWidth));
                    }

                    break;
                case Tool.Stamp:
                    _drafts[_side].Add(CanvasOp.StampAt(_context.Utensil.Stamp, (ushort)point.x, (ushort)point.y, _stampRotation));
                    break;
                case Tool.Text:
                    ClearLivePreview();
                    Rect box = Rect.MinMaxRect(
                        Mathf.Min(_dragStart.x, point.x),
                        Mathf.Min(_dragStart.y, point.y),
                        Mathf.Max(_dragStart.x, point.x),
                        Mathf.Max(_dragStart.y, point.y));
                    if (box.width >= CanvasLimits.MinBoxSide && box.height >= CanvasLimits.MinBoxSide)
                    {
                        OpenTextBox(new RectInt((int)box.x, (int)box.y, (int)box.width, (int)box.height));
                    }
                    else
                    {
                        // A click instead of a drag: a box from there to the margins.
                        int x = (int)point.x;
                        int y = (int)point.y;
                        OpenTextBox(new RectInt(x, y, _canvas.PageWidth - (int)Margin - x, _canvas.PageHeight - (int)Margin - y));
                    }

                    return;
            }

            ClearLivePreview();
            RebuildDraft();
        }

        private void OnWheel(WheelEvent evt)
        {
            if (_tool != Tool.Stamp)
            {
                return;
            }

            _stampRotation = (short)((((_stampRotation + (evt.delta.y > 0 ? 10 : -10)) % 360) + 360) % 360);
            Vector2 point = ToPage(evt.localMousePosition);
            ShowLivePreview(CanvasOp.StampAt(_context.Utensil.Stamp, (ushort)point.x, (ushort)point.y, _stampRotation));
            evt.StopPropagation();
        }

        private void AddStrokePoint(Vector2 point)
        {
            if (_stroke.Count >= CanvasLimits.MaxPointsPerStroke * 2)
            {
                return;
            }

            int count = _stroke.Count;
            if (count >= 2 && Vector2.Distance(new Vector2(_stroke[count - 2], _stroke[count - 1]), point) < MinPointSpacing)
            {
                return;
            }

            _stroke.Add((ushort)point.x);
            _stroke.Add((ushort)point.y);
        }

        private void ShowLivePreview(CanvasOp op)
        {
            ClearLivePreview();
            _livePreview = CanvasVisuals.Create(op);
            if (_livePreview == null || _draftPage == null)
            {
                return;
            }

            _livePreview.pickingMode = PickingMode.Ignore;
            _draftPage.Add(_livePreview);
        }

        private void ShowBoxPreview(Vector2 from, Vector2 to)
        {
            ClearLivePreview();
            DashedBox preview = new((Color)_context.Utensil.Ink) { pickingMode = PickingMode.Ignore };
            preview.style.position = Position.Absolute;
            preview.style.left = Mathf.Min(from.x, to.x) * _scale;
            preview.style.top = Mathf.Min(from.y, to.y) * _scale;
            preview.style.width = Mathf.Abs(to.x - from.x) * _scale;
            preview.style.height = Mathf.Abs(to.y - from.y) * _scale;
            _livePreview = preview;
            _pageHost.Add(preview);
        }

        private void ClearLivePreview()
        {
            _livePreview?.RemoveFromHierarchy();
            _livePreview = null;
        }

        // ---------------------------------------------------------------- helpers

        private static void Fill(VisualElement element)
        {
            element.style.position = Position.Absolute;
            element.style.left = 0;
            element.style.top = 0;
            element.style.right = 0;
            element.style.bottom = 0;
        }

        private static void NoInsets(VisualElement element)
        {
            element.style.marginLeft = 0;
            element.style.marginRight = 0;
            element.style.marginTop = 0;
            element.style.marginBottom = 0;
            element.style.paddingLeft = 0;
            element.style.paddingRight = 0;
            element.style.paddingTop = 0;
            element.style.paddingBottom = 0;
        }

        private static void Border(VisualElement element, Color color, float width)
        {
            element.style.borderLeftWidth = width;
            element.style.borderRightWidth = width;
            element.style.borderTopWidth = width;
            element.style.borderBottomWidth = width;
            element.style.borderLeftColor = color;
            element.style.borderRightColor = color;
            element.style.borderTopColor = color;
            element.style.borderBottomColor = color;
        }

        private static void Radius(VisualElement element, float radius)
        {
            element.style.borderTopLeftRadius = radius;
            element.style.borderTopRightRadius = radius;
            element.style.borderBottomLeftRadius = radius;
            element.style.borderBottomRightRadius = radius;
        }

        private static float ScreenScale(VisualElement layerRoot)
        {
            float panelHeight = layerRoot.panel?.visualTree?.layout.height ?? 0f;
            return panelHeight > 1f ? Screen.height / panelHeight : 1f;
        }

        /// <summary>A rectangle outlined in dashes (USS has no dotted border), tinted with the ink.</summary>
        private sealed class DashedBox : VisualElement
        {
            private const float Dash = 9f;
            private const float Gap = 6f;

            private readonly Color _color;

            public DashedBox(Color ink)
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
}
