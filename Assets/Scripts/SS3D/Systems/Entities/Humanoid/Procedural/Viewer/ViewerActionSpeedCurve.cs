using UnityEngine;
using UnityEngine.UIElements;
using static SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerHoldWidgets;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The timeline's SPEED row: the clip's speed curve (<see cref="ActionClip.SpeedAt"/>) over its time, 1× across the middle,
    /// 4× at the top and a quarter at the bottom. Pressing the row adds a point there and drags it; a point drags in time and
    /// speed (snapping to 1× near the middle); a right click takes one away. Each drag is one undo step.
    /// </summary>
    internal sealed class ViewerActionSpeedCurve
    {
        private const float PickPixels = 8f;
        private const float SnapToOne = 0.06f;
        private const float Inset = 3f;

        private static readonly Color CurveColor = new(0.45f, 0.9f, 0.8f);
        private static readonly Color OneColor = new(1f, 1f, 1f, 0.18f);

        private readonly ViewerHoldSetup _setup;
        private readonly System.Collections.Generic.List<VisualElement> _points = new();
        private VisualElement _row;
        private Label _readout;
        private ActionClip _builtClip;
        private int _builtVersion = -1;
        private float _builtLength = -1f;
        private int _dragged = -1;
        private bool _moved;

        internal ViewerActionSpeedCurve(ViewerHoldSetup setup)
        {
            _setup = setup;
        }

        internal bool Dragging => _dragged >= 0;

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
                    point.style.left = UnityEngine.UIElements.Length.Percent(clip.Speed[i].x / length * 100f);
                    point.style.top = Mathf.Round(Y(clip.Speed[i].y)) - 4f;
                    point.EnableInClassList("is-selected", i == _dragged);
                    _points.Add(point);
                }
            }

            _row.MarkDirtyRepaint();
        }

        /// <summary>A press on the row: takes a point away (right button), drags the one under it, or adds one and drags that.</summary>
        internal void Down(Vector2 point, int button)
        {
            ActionClip clip = Stage.Editor.Clip;
            float length = Length();
            if (clip == null || length <= 0f)
            {
                return;
            }

            int under = PointUnder(clip, point, length);
            if (button == 1)
            {
                if (under >= 0)
                {
                    Stage.Editor.PushUndo();
                    clip.RemoveSpeedPoint(under);
                    Stage.Editor.Edited();
                }

                return;
            }

            if (button != 0)
            {
                return;
            }

            Stage.Editor.PushUndo();
            _moved = under < 0;
            _dragged = under >= 0 ? under : clip.AddSpeedPoint(TimeAt(point.x, length), SpeedAt(point.y));
            if (under < 0)
            {
                Stage.Editor.Edited();
            }

            ShowReadout(clip);
        }

        internal void Move(Vector2 point)
        {
            ActionClip clip = Stage.Editor.Clip;
            float length = Length();
            if (_dragged < 0 || clip == null || _dragged >= clip.Speed.Count || length <= 0f)
            {
                return;
            }

            _dragged = clip.SetSpeedPoint(_dragged, TimeAt(point.x, length), SpeedAt(point.y));
            _moved = true;
            Stage.Editor.Edited();
            ShowReadout(clip);
        }

        internal void Up()
        {
            if (_dragged >= 0 && !_moved)
            {
                // Pressed a point and let go where it was: no edit, no undo step.
                Stage.Editor.DropUndo();
            }

            _dragged = -1;
            _builtVersion = -1;
            SetShown(_readout, false);
        }

        private void ShowReadout(ActionClip clip)
        {
            if (_dragged < 0 || _dragged >= clip.Speed.Count)
            {
                return;
            }

            Vector2 at = clip.Speed[_dragged];
            SetShown(_readout, true);
            ViewerActionPanels.SetText(_readout, $"X{at.y:0.00}  @ {at.x:0.000} S");
        }

        private int PointUnder(ActionClip clip, Vector2 point, float length)
        {
            float width = _row.layout.width;
            Vector2 local = point - _row.layout.position;
            int best = -1;
            float bestPixels = PickPixels;
            for (int i = 0; i < clip.Speed.Count; i++)
            {
                Vector2 at = new(clip.Speed[i].x / length * width, Y(clip.Speed[i].y));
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

        /// <summary>The speed at a height on the row: 1× across the middle, doubling every quarter of the row up.</summary>
        private float SpeedAt(float lanesY)
        {
            float half = Mathf.Max(1f, (_row.layout.height * 0.5f) - Inset);
            float share = Mathf.Clamp(((_row.layout.height * 0.5f) - (lanesY - _row.layout.yMin)) / half, -1f, 1f);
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
        }
    }
}
