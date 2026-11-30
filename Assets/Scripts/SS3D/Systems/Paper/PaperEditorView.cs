using System;
using System.Collections.Generic;
using SS3D.Systems.Inputs;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Paper
{
    /// <summary>
    /// The page window: the side as written, your unconfirmed edits drawn live on top, and the tools your utensil
    /// allows. Text: the default box fills the page inside the margins; drag on the page for a new box. Draw:
    /// freehand. Line: straight lines (all a borg gets). Stamp: click to stamp, scroll to turn it. Undo only steps
    /// back through unconfirmed edits. Confirm hands the drafts to <see cref="PaperEditorController"/>, which sends
    /// them; the server's answer comes back through <see cref="ShowRefusal"/> or <see cref="ClearDrafts"/>.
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

        private static readonly Color Backdrop = new(0f, 0f, 0f, 0.6f);
        private static readonly Color PanelColor = new(0.12f, 0.13f, 0.15f, 0.96f);

        private readonly NetworkedCanvas _canvas;
        private readonly CanvasEditorContext _context;
        private readonly List<CanvasOp>[] _drafts;
        private readonly InputTextEntryScope _textScope = new();

        private VisualElement _root;
        private VisualElement _pageHost;
        private VisualElement _committedPage;
        private VisualElement _draftPage;
        private VisualElement _input;
        private TextField _textField;
        private Label _status;
        private Label _sideLabel;
        private readonly Dictionary<Tool, Button> _toolButtons = new();
        private Button _confirm;
        private Button _undo;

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
            _root.style.position = Position.Absolute;
            _root.style.left = 0;
            _root.style.top = 0;
            _root.style.right = 0;
            _root.style.bottom = 0;
            _root.style.backgroundColor = Backdrop;
            _root.style.flexDirection = FlexDirection.Row;
            _root.style.justifyContent = Justify.Center;
            _root.style.alignItems = Align.Center;
            _root.pickingMode = PickingMode.Position;

            float available = Mathf.Max(320f, (Screen.height * 0.86f) / Mathf.Max(1f, ScreenScale(layerRoot)));
            _scale = available / _canvas.PageHeight;

            _pageHost = new VisualElement { name = "paper-editor-page" };
            _pageHost.style.width = _canvas.PageWidth * _scale;
            _pageHost.style.height = _canvas.PageHeight * _scale;
            // Square corners: a rounded clip needs the stencil, which the shell's panel draws as a solid block.
            _pageHost.style.overflow = Overflow.Hidden;
            _root.Add(_pageHost);

            _input = new VisualElement { name = "paper-editor-input" };
            _input.style.position = Position.Absolute;
            _input.style.left = 0;
            _input.style.top = 0;
            _input.style.right = 0;
            _input.style.bottom = 0;
            _input.RegisterCallback<PointerDownEvent>(OnPointerDown);
            _input.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            _input.RegisterCallback<PointerUpEvent>(OnPointerUp);
            _input.RegisterCallback<WheelEvent>(OnWheel);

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
            if (_status != null)
            {
                _status.text = string.IsNullOrEmpty(reason) ? "That didn't work." : reason;
            }

            SetConfirmEnabled(true);
        }

        /// <summary>The server took a side's drafts: they're on the page now.</summary>
        public void ClearDrafts(int side)
        {
            if (side >= 0 && side < _drafts.Length)
            {
                _drafts[side].Clear();
            }

            if (_status != null)
            {
                _status.text = string.Empty;
            }

            SetConfirmEnabled(true);
            RebuildDraft();
        }

        /// <summary>The side's written edits changed (ours landed, or someone else wrote).</summary>
        public void RefreshCommitted(int side)
        {
            if (side == _side)
            {
                RebuildCommitted();
            }
        }

        private VisualElement BuildToolbar()
        {
            VisualElement bar = new() { name = "paper-editor-toolbar" };
            bar.style.marginLeft = 16;
            bar.style.paddingLeft = 10;
            bar.style.paddingRight = 10;
            bar.style.paddingTop = 10;
            bar.style.paddingBottom = 10;
            bar.style.backgroundColor = PanelColor;
            bar.style.width = 150;

            _sideLabel = new Label();
            _sideLabel.style.marginBottom = 8;
            _sideLabel.style.color = Color.white;
            bar.Add(_sideLabel);

            if (_context.CanEdit)
            {
                AddTool(bar, Tool.Text, "Write", WritingModes.Text);
                AddTool(bar, Tool.Freehand, "Draw", WritingModes.Freehand);
                AddTool(bar, Tool.Line, "Line", WritingModes.Line);
                AddTool(bar, Tool.Stamp, "Stamp", WritingModes.Stamp);
                _undo = AddButton(bar, "Undo", Undo);
            }

            AddButton(bar, _canvas.SideCount > 1 ? "Flip" : null, Flip);

            if (_context.CanEdit)
            {
                _confirm = AddButton(bar, "Confirm", Confirm);
            }

            AddButton(bar, "Close", () => CloseRequested?.Invoke());

            _status = new Label { name = "paper-editor-status" };
            _status.style.whiteSpace = WhiteSpace.Normal;
            _status.style.color = new Color(1f, 0.7f, 0.55f);
            _status.style.marginTop = 8;
            bar.Add(_status);
            return bar;
        }

        private void AddTool(VisualElement bar, Tool tool, string label, WritingModes mode)
        {
            if ((_context.Utensil.Modes & mode) == 0)
            {
                return;
            }

            Button button = AddButton(bar, label, () => SelectTool(tool));
            _toolButtons[tool] = button;
        }

        private static Button AddButton(VisualElement bar, string label, Action onClick)
        {
            if (label == null)
            {
                return null;
            }

            Button button = new(onClick) { text = label };
            button.style.marginBottom = 4;
            button.style.height = 30;
            bar.Add(button);
            return button;
        }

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
                pair.Value.style.unityFontStyleAndWeight = pair.Key == tool ? FontStyle.Bold : FontStyle.Normal;
                pair.Value.style.borderBottomColor = pair.Key == tool ? (Color)_context.Utensil.Ink : Color.clear;
                pair.Value.style.borderBottomWidth = pair.Key == tool ? 3 : 0;
            }

            if (tool == Tool.Text)
            {
                OpenTextBox(new RectInt((int)Margin, (int)Margin, _canvas.PageWidth - (int)(Margin * 2), _canvas.PageHeight - (int)(Margin * 2)));
            }

            ClearLivePreview();
        }

        private void ShowSide(int side)
        {
            CommitTextField();
            _side = Mathf.Clamp(side, 0, _canvas.SideCount - 1);
            if (_sideLabel != null)
            {
                _sideLabel.text = _canvas.SideCount > 1 ? (_side == 0 ? "Front" : "Back") : string.Empty;
            }

            RebuildCommitted();
            RebuildDraft();
            if (_tool == Tool.Text)
            {
                OpenTextBox(new RectInt((int)Margin, (int)Margin, _canvas.PageWidth - (int)(Margin * 2), _canvas.PageHeight - (int)(Margin * 2)));
            }
        }

        private void Flip()
        {
            ShowSide((_side + 1) % _canvas.SideCount);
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

            _textField?.BringToFront();
        }

        private void OpenTextBox(RectInt box)
        {
            CommitTextField();
            _textBox = box;
            if (_textField == null)
            {
                _textField = new TextField { multiline = true, name = "paper-editor-text" };
                _textField.style.position = Position.Absolute;
                _textField.style.marginLeft = 0;
                _textField.style.marginTop = 0;
                _textField.style.unityFontDefinition = PaperFonts.Get(_context.Handwriting);
                _textField.style.color = (Color)_context.Utensil.Ink;
                _textField.style.fontSize = _context.Utensil.TextSize * _scale;
                _textField.style.whiteSpace = WhiteSpace.Normal;
                _textField.maxLength = CanvasLimits.MaxCharsPerSide;
                VisualElement input = _textField.Q(TextField.textInputUssName);
                if (input != null)
                {
                    input.style.backgroundColor = new Color(0f, 0f, 0f, 0.04f);
                    input.style.borderTopWidth = 0;
                    input.style.borderBottomWidth = 0;
                    input.style.borderLeftWidth = 0;
                    input.style.borderRightWidth = 0;
                    input.style.unityFontDefinition = PaperFonts.Get(_context.Handwriting);
                    input.style.color = (Color)_context.Utensil.Ink;
                    input.style.whiteSpace = WhiteSpace.Normal;
                    input.style.unityTextAlign = TextAnchor.UpperLeft;
                }

                _textField.RegisterCallback<FocusInEvent>(_ => _textScope.Enter());
                _textField.RegisterCallback<FocusOutEvent>(_ => _textScope.Exit());
            }

            _textField.style.left = box.x * _scale;
            _textField.style.top = box.y * _scale;
            _textField.style.width = box.width * _scale;
            _textField.style.height = box.height * _scale;
            _textField.SetValueWithoutNotify(string.Empty);
            _pageHost.Add(_textField);
            _textField.BringToFront();
            _textField.schedule.Execute(() => _textField?.Focus());
        }

        /// <summary>Turns what's typed in the open box into a draft text edit.</summary>
        private void CommitTextField()
        {
            if (_textField == null || _textField.parent == null)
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
            _textField.RemoveFromHierarchy();
            _textScope.Exit();
            RebuildDraft();
        }

        private void Undo()
        {
            if (_textField != null && _textField.parent != null && !string.IsNullOrEmpty(_textField.value))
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
            if (_status != null)
            {
                _status.text = string.Empty;
            }

            if (_drafts[_side].Count == 0)
            {
                SetConfirmEnabled(true);
                if (_status != null)
                {
                    _status.text = "Nothing to confirm on this side.";
                }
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

        private void SetConfirmEnabled(bool enabled) => _confirm?.SetEnabled(enabled);

        private Vector2 ToPage(Vector2 local) => new(
            Mathf.Clamp(local.x / _scale, 0f, _canvas.PageWidth),
            Mathf.Clamp(local.y / _scale, 0f, _canvas.PageHeight));

        private void OnPointerDown(PointerDownEvent evt)
        {
            if (evt.button != 0 || !_context.CanEdit)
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
                        OpenTextBox(new RectInt(x, y, Mathf.Max(CanvasLimits.MinBoxSide, _canvas.PageWidth - (int)Margin - x), Mathf.Max(CanvasLimits.MinBoxSide, _canvas.PageHeight - (int)Margin - y)));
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

        private void ClearLivePreview()
        {
            _livePreview?.RemoveFromHierarchy();
            _livePreview = null;
        }

        private static float ScreenScale(VisualElement layerRoot)
        {
            float panelHeight = layerRoot.panel?.visualTree?.layout.height ?? 0f;
            return panelHeight > 1f ? Screen.height / panelHeight : 1f;
        }
    }
}
