using UnityEngine;
using UnityEngine.UIElements;
using static SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerHoldWidgets;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The timeline's SPEED row: the clip's speed curve (<see cref="ActionClip.SpeedAt"/>) over its time, 1× across the middle,
    /// 4× at the top and a quarter at the bottom. Pressing the row adds a point there and drags it; a point drags in time and
    /// speed (snapping to 1× near the middle). The point last pressed is picked: its way on to the next point is drawn with the
    /// keys' two timing handles (<see cref="ActionClipEasing"/>), which drag as the CURVES lane's do. A right click on a point opens
    /// the key menu for it (<see cref="ViewerKeyMenu"/>: its curve, DELETE). Each drag is one undo step.
    /// </summary>
    internal sealed class ViewerActionSpeedCurve
    {
        private const float PickPixels = 8f;
        private const float SnapToOne = 0.06f;
        private const float Inset = 3f;
        private const float HandlePixels = 7f;
        private const float SnapToPreset = 0.02f;

        private static readonly Color CurveColor = new(0.45f, 0.9f, 0.8f);
        private static readonly Color OneColor = new(1f, 1f, 1f, 0.18f);
        private static readonly Color ArmColor = new(1f, 1f, 1f, 0.35f);

        private readonly ViewerHoldSetup _setup;
        private readonly System.Collections.Generic.List<VisualElement> _points = new();
        private VisualElement _row;
        private Label _readout;
        private ActionClip _builtClip;
        private int _builtVersion = -1;
        private float _builtLength = -1f;
        private int _dragged = -1;
        private int _picked = -1;
        // A handle of the picked point's curve being dragged (1 or 2; 0: none), and the curve's handles at the press.
        private int _handle;
        private Vector4 _startHandles;
        private bool _moved;
        // Where the press was, and the drag's edit (ViewerClipEdits.Begin): a press on a point opens it, so does an added point.
        private Vector2 _press;
        private int _edit;

        internal ViewerActionSpeedCurve(ViewerHoldSetup setup)
        {
            _setup = setup;
        }

        internal bool Dragging => _dragged >= 0 || _handle != 0;

        /// <summary>The picked point's way on to the next, or null with none picked.</summary>
        internal ActionClipEase? PickedEase
        {
            get
            {
                ActionClip clip = Stage.Editor.Clip;
                return clip != null && _picked >= 0 && _picked < clip.Speed.Count ? clip.Speed[_picked].Ease : null;
            }
        }

        private ViewerActionStage Stage => _setup.Actions;

        internal VisualElement Build(VisualElement lanes)
        {
            _row = El(lanes, "ih-tl__row", "ih-tl__row--curve", "ih-hue-curve");
            _row.pickingMode = PickingMode.Ignore;
            _row.generateVisualContent += Draw;
            _readout = Txt(_row, string.Empty, "ih-tl__curve-readout");
            _readout.pickingMode = PickingMode.Ignore;
            SetShown(_readout, false);
            return _row;
        }

        /// <summary><paramref name="point"/>, in the lanes' space, is on the row.</summary>
        internal bool Owns(Vector2 point) => point.y >= _row.layout.yMin && point.y <= _row.layout.yMax;

        /// <summary>Every frame: the points follow the clip, the line is drawn again when it changes.</summary>
        internal void Refresh()
        {
            ActionClip clip = Stage.Editor.Clip;
            float length = Length();
            int version = clip != null ? clip.Version : -1;
            if (clip == _builtClip && version == _builtVersion && Mathf.Approximately(length, _builtLength))
            {
                return;
            }

            if (clip != _builtClip || clip == null || _picked >= clip.Speed.Count)
            {
                _picked = -1;
            }

            _builtClip = clip;
            _builtVersion = version;
            _builtLength = length;
            _row.EnableInClassList("is-off", clip == null);
            foreach (VisualElement point in _points)
            {
                point.RemoveFromHierarchy();
            }

            _points.Clear();
            if (clip != null && length > 0f)
            {
                for (int i = 0; i < clip.Speed.Count; i++)
                {
                    VisualElement point = El(_row, "ih-tl__speed-pt");
                    point.pickingMode = PickingMode.Ignore;
                    point.style.left = UnityEngine.UIElements.Length.Percent(clip.Speed[i].Time / length * 100f);
                    point.style.top = Mathf.Round(Y(clip.Speed[i].Speed)) - 4f;
                    point.EnableInClassList("is-selected", i == _picked);
                    _points.Add(point);
                }
            }

            _row.MarkDirtyRepaint();
        }

        /// <summary>A left press on the row: takes the picked point's curve handle under it, else drags the point under it, or adds one and drags that.</summary>
        internal void Down(Vector2 point, int button)
        {
            ActionClip clip = Stage.Editor.Clip;
            float length = Length();
            if (clip == null || length <= 0f || button != 0)
            {
                return;
            }

            _press = point;
            _handle = HandleUnder(clip, point, length);
            if (_handle != 0)
            {
                _startHandles = ActionClipEasing.HandlesOf(clip.Speed[_picked].Ease, clip.Speed[_picked].Handles);
                _edit = 0;
                _moved = false;
                return;
            }

            int under = PointUnder(clip, point, length);
            _edit = Stage.Editor.Edits.Begin("the speed curve");
            _moved = under < 0;
            _dragged = under >= 0 ? under : clip.AddSpeedPoint(TimeAt(point.x, length), SpeedAt(point.y));
            _picked = _dragged;
            ShowReadout(clip);
        }

        /// <summary>A right click: picks the point under <paramref name="point"/> for the menu; false off the points.</summary>
        internal bool PickForMenu(Vector2 point)
        {
            ActionClip clip = Stage.Editor.Clip;
            float length = Length();
            int under = clip != null && length > 0f ? PointUnder(clip, point, length) : -1;
            if (under >= 0)
            {
                _picked = under;
                _builtVersion = -1;
            }

            return under >= 0;
        }

        /// <summary>The picked point's way on to the next becomes <paramref name="ease"/>: one undo step.</summary>
        internal void SetPickedEase(ActionClipEase ease)
        {
            ActionClip clip = Stage.Editor.Clip;
            int index = _picked;
            if (clip != null && index >= 0 && index < clip.Speed.Count)
            {
                Stage.Editor.Edits.Change("a speed curve", () => clip.SetSpeedEase(index, ease, Vector4.zero));
            }
        }

        /// <summary>Takes the picked point away: one undo step.</summary>
        internal void RemovePicked()
        {
            ActionClip clip = Stage.Editor.Clip;
            int index = _picked;
            if (clip != null && index >= 0 && index < clip.Speed.Count)
            {
                Stage.Editor.Edits.Change("a speed point", () => clip.RemoveSpeedPoint(index));
            }

            _picked = -1;
        }

        internal void Move(Vector2 point)
        {
            ActionClip clip = Stage.Editor.Clip;
            float length = Length();
            if (_handle != 0)
            {
                MoveHandle(clip, point, length);
                return;
            }

            if (_dragged < 0 || clip == null || _dragged >= clip.Speed.Count || length <= 0f)
            {
                return;
            }

            if (!Stage.Editor.Edits.Owns(_edit))
            {
                // Cancelled (Esc): the point is back where it was; the rest of the drag does nothing.
                _dragged = -1;
                return;
            }

            if (!_moved && Vector2.Distance(point, _press) < ViewerGizmo.DragPixels)
            {
                return;
            }

            _dragged = clip.SetSpeedPoint(_dragged, TimeAt(point.x, length), SpeedAt(point.y));
            _picked = _dragged;
            _moved = true;
            ShowReadout(clip);
        }

        /// <summary>The picked point's curve follows the dragged handle: its progress from this point's speed to the next's.</summary>
        private void MoveHandle(ActionClip clip, Vector2 point, float length)
        {
            if (clip == null || length <= 0f || _picked < 0 || _picked + 1 >= clip.Speed.Count)
            {
                _handle = 0;
                return;
            }

            if (_moved && !Stage.Editor.Edits.Owns(_edit))
            {
                // Cancelled (Esc): the curve is back; the rest of the drag does nothing.
                _handle = 0;
                return;
            }

            if (!_moved && Vector2.Distance(point, _press) < ViewerGizmo.DragPixels)
            {
                return;
            }

            if (!_moved)
            {
                _edit = Stage.Editor.Edits.Begin("a speed curve");
                _moved = true;
            }

            ActionClipSpeedPoint a = clip.Speed[_picked];
            ActionClipSpeedPoint b = clip.Speed[_picked + 1];
            float x0 = a.Time / length * _row.layout.width;
            float x1 = b.Time / length * _row.layout.width;
            float x = Mathf.Clamp01((point.x - _row.layout.xMin - x0) / Mathf.Max(1f, x1 - x0));
            float y = (SpeedAt(point.y, false) - a.Speed) / (b.Speed - a.Speed);
            Vector4 handles = _handle == 1 ? new Vector4(x, y, _startHandles.z, _startHandles.w) : new Vector4(_startHandles.x, _startHandles.y, x, y);
            handles = ActionClipEasing.Clamped(handles);
            ActionClipEase ease = ActionClipEasing.PresetOf(handles, SnapToPreset);
            clip.SetSpeedEase(_picked, ease, handles);
            SetShown(_readout, true);
            ViewerActionPanels.SetText(_readout, ease != ActionClipEase.Custom ? ease.ToString().ToUpperInvariant()
                : $"{handles.x:0.00} {handles.y:0.00}  ·  {handles.z:0.00} {handles.w:0.00}");
        }

        /// <summary>The picked point's curve handle (1 or 2) under <paramref name="point"/>, or 0.</summary>
        private int HandleUnder(ActionClip clip, Vector2 point, float length)
        {
            if (!TryHandles(clip, length, out Vector2 first, out Vector2 second, out _, out _))
            {
                return 0;
            }

            Vector2 local = point - _row.layout.position;
            float toFirst = Vector2.Distance(local, first);
            float toSecond = Vector2.Distance(local, second);
            return Mathf.Min(toFirst, toSecond) > HandlePixels ? 0 : toFirst <= toSecond ? 1 : 2;
        }

        /// <summary>
        /// The picked point's curve handles and its ends, in the row's pixels: false when it has no next point, holds, goes
        /// nowhere (the same speed both ends) or is too short to show them.
        /// </summary>
        private bool TryHandles(ActionClip clip, float length, out Vector2 first, out Vector2 second, out Vector2 start, out Vector2 end)
        {
            first = second = start = end = default;
            if (clip == null || length <= 0f || _picked < 0 || _picked + 1 >= clip.Speed.Count)
            {
                return false;
            }

            ActionClipSpeedPoint a = clip.Speed[_picked];
            ActionClipSpeedPoint b = clip.Speed[_picked + 1];
            float width = _row.layout.width;
            float x0 = a.Time / length * width;
            float x1 = b.Time / length * width;
            if (a.Ease == ActionClipEase.Hold || Mathf.Abs(b.Speed - a.Speed) < 1e-3f || x1 - x0 < 14f)
            {
                return false;
            }

            Vector4 h = ActionClipEasing.HandlesOf(a.Ease, a.Handles);
            start = new Vector2(x0, Y(a.Speed));
            end = new Vector2(x1, Y(b.Speed));
            first = new Vector2(Mathf.Lerp(x0, x1, h.x), Y(Mathf.LerpUnclamped(a.Speed, b.Speed, h.y)));
            second = new Vector2(Mathf.Lerp(x0, x1, h.z), Y(Mathf.LerpUnclamped(a.Speed, b.Speed, h.w)));
            return true;
        }

        internal void Up()
        {
            // A point pressed and let go where it was changed nothing: the edit closes with no undo step.
            if (Stage.Editor.Edits.Owns(_edit))
            {
                Stage.Editor.Edits.End();
            }

            _edit = 0;
            _dragged = -1;
            _handle = 0;
            _builtVersion = -1;
            SetShown(_readout, false);
        }

        private void ShowReadout(ActionClip clip)
        {
            if (_dragged < 0 || _dragged >= clip.Speed.Count)
            {
                return;
            }

            ActionClipSpeedPoint at = clip.Speed[_dragged];
            SetShown(_readout, true);
            ViewerActionPanels.SetText(_readout, $"X{at.Speed:0.00}  @ {at.Time:0.000} S");
        }

        private int PointUnder(ActionClip clip, Vector2 point, float length)
        {
            float width = _row.layout.width;
            Vector2 local = point - _row.layout.position;
            int best = -1;
            float bestPixels = PickPixels;
            for (int i = 0; i < clip.Speed.Count; i++)
            {
                Vector2 at = new(clip.Speed[i].Time / length * width, Y(clip.Speed[i].Speed));
                float pixels = Vector2.Distance(at, local);
                if (pixels < bestPixels)
                {
                    best = i;
                    bestPixels = pixels;
                }
            }

            return best;
        }

        private float Length()
        {
            HumanoidAction action = Stage.Source;
            return action != null ? action.Length : 0f;
        }

        private float TimeAt(float x, float length)
        {
            float width = _row.layout.width;
            float time = width > 0f ? Mathf.Clamp01(x / width) * length : 0f;
            return Mathf.Round(time / ViewerActionStage.FrameSeconds) * ViewerActionStage.FrameSeconds;
        }

        /// <summary>The speed at a height on the row: 1× across the middle, doubling every quarter of the row up (and, <paramref name="onRow"/>, held on it, near 1× snapped to it).</summary>
        private float SpeedAt(float lanesY, bool onRow = true)
        {
            float half = Mathf.Max(1f, (_row.layout.height * 0.5f) - Inset);
            float share = ((_row.layout.height * 0.5f) - (lanesY - _row.layout.yMin)) / half;
            if (!onRow)
            {
                return Mathf.Pow(2f, share * 2f);
            }

            share = Mathf.Clamp(share, -1f, 1f);
            if (Mathf.Abs(share) < SnapToOne)
            {
                return 1f;
            }

            return Mathf.Pow(2f, share * 2f);
        }

        private float Y(float speed)
        {
            float height = _row.layout.height;
            float half = Mathf.Max(1f, (height * 0.5f) - Inset);
            float share = Mathf.Clamp(Mathf.Log(Mathf.Max(0.01f, speed), 2f) * 0.5f, -1f, 1f);
            return (height * 0.5f) - (share * half);
        }

        private void Draw(MeshGenerationContext context)
        {
            float width = _row.layout.width;
            float height = _row.layout.height;
            if (width <= 0f || height <= 0f)
            {
                return;
            }

            Painter2D painter = context.painter2D;
            painter.lineWidth = 1f;
            painter.strokeColor = OneColor;
            painter.BeginPath();
            painter.MoveTo(new Vector2(0f, height * 0.5f));
            painter.LineTo(new Vector2(width, height * 0.5f));
            painter.Stroke();

            ActionClip clip = Stage.Editor.Clip;
            float length = Length();
            if (clip == null || length <= 0f)
            {
                return;
            }

            painter.lineWidth = 2f;
            painter.strokeColor = CurveColor;
            painter.BeginPath();
            const int samples = 96;
            for (int i = 0; i <= samples; i++)
            {
                float share = i / (float)samples;
                Vector2 at = new(share * width, Y(clip.SpeedAt(share * length)));
                if (i == 0)
                {
                    painter.MoveTo(at);
                }
                else
                {
                    painter.LineTo(at);
                }
            }

            painter.Stroke();
            if (!TryHandles(clip, length, out Vector2 first, out Vector2 second, out Vector2 start, out Vector2 end))
            {
                return;
            }

            painter.lineWidth = 1f;
            painter.strokeColor = ArmColor;
            painter.BeginPath();
            painter.MoveTo(start);
            painter.LineTo(first);
            painter.MoveTo(end);
            painter.LineTo(second);
            painter.Stroke();
            painter.fillColor = CurveColor;
            foreach (Vector2 handle in new[] { first, second })
            {
                painter.BeginPath();
                painter.Arc(handle, 3f, 0f, 360f);
                painter.Fill();
            }
        }
    }
}
