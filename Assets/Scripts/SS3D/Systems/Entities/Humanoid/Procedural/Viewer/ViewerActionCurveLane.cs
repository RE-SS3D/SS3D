using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using static SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerHoldWidgets;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The timeline's CURVES lane, under the key rows: each picked key's timing on to its track's next key, drawn over that
    /// stretch of time in the track's colour (<see cref="ActionClipEasing"/>: progress up, from 0 at the key to 1 at the next).
    /// Each curve has two handles; dragging one gives every picked key that curve (CUSTOM), back to a preset when it lands on
    /// one. A drag is one edit (<see cref="ViewerClipEdits.Begin"/>) once it has gone <see cref="ViewerGizmo.DragPixels"/>.
    /// A press off the handles scrubs, as the rest of the timeline does.
    /// </summary>
    internal sealed class ViewerActionCurveLane
    {
        private const float HandlePixels = 7f;
        private const float Inset = 4f;
        private const float SnapToPreset = 0.02f;
        private const int Samples = 32;

        private static readonly Color GuideColor = new(1f, 1f, 1f, 0.12f);
        private static readonly Color ArmColor = new(1f, 1f, 1f, 0.35f);

        private readonly ViewerHoldSetup _setup;
        private readonly List<Segment> _segments = new();
        private VisualElement _row;
        private Label _hint;
        private Label _readout;
        private int _signature;
        // The dragged handle: its key's id, which of the two, the curve's handles at the press, where the press was, and the edit.
        private int _keyId;
        private int _handle;
        private Vector4 _start;
        private Vector2 _press;
        private bool _moved;
        private int _edit;

        internal ViewerActionCurveLane(ViewerHoldSetup setup)
        {
            _setup = setup;
        }

        internal bool Dragging => _keyId != 0;

        private ViewerActionStage Stage => _setup.Actions;

        internal void BuildLabel(VisualElement labels)
        {
            Txt(labels, "CURVES", "ih-tl__label", "ih-tl__label--timing", "ih-hue-pick");
        }

        internal void BuildRow(VisualElement lanes)
        {
            _row = El(lanes, "ih-tl__row", "ih-tl__row--timing", "ih-hue-pick");
            _row.pickingMode = PickingMode.Ignore;
            _row.generateVisualContent += Draw;
            _hint = Txt(_row, "PICK KEYS TO SEE THEIR CURVES", "ih-tl__timing-hint");
            _readout = Txt(_row, string.Empty, "ih-tl__timing-readout");
            _hint.pickingMode = PickingMode.Ignore;
            _readout.pickingMode = PickingMode.Ignore;
            SetShown(_readout, false);
        }

        /// <summary>Every frame: the curves are drawn again when the clip, the pick or the lane's size changes.</summary>
        internal void Refresh()
        {
            ActionClip clip = Stage.Editor.Clip;
            SetShown(_row, clip != null);
            Collect();
            int signature = (clip != null ? clip.Version : -1) * 31;
            foreach (Segment segment in _segments)
            {
                signature = (signature * 17) + segment.Key.Id;
            }

            signature = (signature * 17) + Mathf.RoundToInt(_row.layout.width) + (Mathf.RoundToInt(_row.layout.height) * 4099);
            SetShown(_hint, _segments.Count == 0);
            if (signature != _signature)
            {
                _signature = signature;
                _row.MarkDirtyRepaint();
            }
        }

        /// <summary>A press at <paramref name="point"/> (the lanes' pixels): true when it took a handle, whose drag starts.</summary>
        internal bool Down(Vector2 point)
        {
            if (Stage.Editor.Clip == null || !Owns(point))
            {
                return false;
            }

            Collect();
            Vector2 local = point - _row.layout.position;
            float best = HandlePixels;
            foreach (Segment segment in _segments)
            {
                if (segment.Key.Ease == ActionClipEase.Hold)
                {
                    continue;
                }

                Vector4 h = ActionClipEasing.HandlesOf(segment.Key);
                for (int handle = 1; handle <= 2; handle++)
                {
                    float pixels = Vector2.Distance(local, HandlePoint(segment, h, handle));
                    if (pixels < best)
                    {
                        best = pixels;
                        _keyId = segment.Key.Id;
                        _handle = handle;
                        _start = h;
                    }
                }
            }

            if (_keyId == 0)
            {
                return false;
            }

            _press = point;
            _moved = false;
            _edit = 0;
            return true;
        }

        internal void Move(Vector2 point)
        {
            ViewerClipEditor editor = Stage.Editor;
            ActionClip clip = editor.Clip;
            if (_keyId == 0 || clip == null)
            {
                return;
            }

            if (_moved && !editor.Edits.Owns(_edit))
            {
                // Cancelled (Esc): the curves are back; the rest of the drag does nothing.
                Up();
                return;
            }

            if (!_moved && Vector2.Distance(point, _press) < ViewerGizmo.DragPixels)
            {
                return;
            }

            Collect();
            Segment segment = _segments.Find(s => s.Key.Id == _keyId);
            if (segment == null)
            {
                Up();
                return;
            }

            if (!_moved)
            {
                _edit = editor.Edits.Begin("a curve");
                _moved = true;
            }

            Vector2 local = point - _row.layout.position;
            float span = Mathf.Max(1f, segment.X1 - segment.X0);
            float x = Mathf.Clamp01((local.x - segment.X0) / span);
            float y = Progress(local.y);
            Vector4 handles = _handle == 1 ? new Vector4(x, y, _start.z, _start.w) : new Vector4(_start.x, _start.y, x, y);
            handles = ActionClipEasing.Clamped(handles);
            ActionClipEase ease = ActionClipEasing.PresetOf(handles, SnapToPreset);
            editor.Selection.SetEaseNow(ease, handles);
            SetShown(_readout, true);
            ViewerActionPanels.SetText(_readout, ease != ActionClipEase.Custom ? ease.ToString().ToUpperInvariant()
                : $"{handles.x:0.00} {handles.y:0.00}  ·  {handles.z:0.00} {handles.w:0.00}");
        }

        /// <summary>Let go: one undo step if a handle moved.</summary>
        internal void Up()
        {
            if (_moved && Stage.Editor.Edits.Owns(_edit))
            {
                Stage.Editor.Edits.End();
            }

            _keyId = 0;
            _moved = false;
            _edit = 0;
            SetShown(_readout, false);
        }

        private bool Owns(Vector2 point) =>
            _row.resolvedStyle.display != DisplayStyle.None && point.y >= _row.layout.yMin && point.y <= _row.layout.yMax;

        /// <summary>The picked keys that have a next key on their track: their stretches of the lane.</summary>
        private void Collect()
        {
            _segments.Clear();
            HumanoidAction action = Stage.Source;
            float width = _row.layout.width;
            if (Stage.Editor.Clip == null || action == null || action.Length <= 0f || width <= 0f)
            {
                return;
            }

            float perSecond = width / action.Length;
            foreach ((ActionClipTrack track, int index) in Stage.Editor.Selection.Keys())
            {
                if (index + 1 < track.Keys.Count)
                {
                    _segments.Add(new Segment(track.Channel, track.Keys[index], track.Keys[index].Time * perSecond, track.Keys[index + 1].Time * perSecond));
                }
            }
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
            painter.strokeColor = GuideColor;
            foreach (float level in new[] { 0f, 1f })
            {
                painter.BeginPath();
                painter.MoveTo(new Vector2(0f, Y(level)));
                painter.LineTo(new Vector2(width, Y(level)));
                painter.Stroke();
            }

            foreach (Segment segment in _segments)
            {
                DrawSegment(painter, segment);
            }
        }

        private void DrawSegment(Painter2D painter, Segment segment)
        {
            Color color = ViewerActionKeyRows.TrackColor(segment.Channel);
            painter.lineWidth = 2f;
            painter.strokeColor = color;
            painter.BeginPath();
            painter.MoveTo(new Vector2(segment.X0, Y(0f)));
            if (segment.Key.Ease == ActionClipEase.Hold)
            {
                painter.LineTo(new Vector2(segment.X1, Y(0f)));
                painter.LineTo(new Vector2(segment.X1, Y(1f)));
                painter.Stroke();
                return;
            }

            Vector4 h = ActionClipEasing.HandlesOf(segment.Key);
            for (int i = 1; i <= Samples; i++)
            {
                float s = i / (float)Samples;
                float x = ActionClipEasing.Cubic(h.x, h.z, s);
                float y = ActionClipEasing.Cubic(h.y, h.w, s);
                painter.LineTo(new Vector2(Mathf.Lerp(segment.X0, segment.X1, x), Y(y)));
            }

            painter.Stroke();
            if (segment.X1 - segment.X0 < 14f)
            {
                return;
            }

            Vector2 start = new(segment.X0, Y(0f));
            Vector2 end = new(segment.X1, Y(1f));
            Vector2 first = HandlePoint(segment, h, 1);
            Vector2 second = HandlePoint(segment, h, 2);
            painter.lineWidth = 1f;
            painter.strokeColor = ArmColor;
            painter.BeginPath();
            painter.MoveTo(start);
            painter.LineTo(first);
            painter.MoveTo(end);
            painter.LineTo(second);
            painter.Stroke();
            painter.fillColor = color;
            foreach (Vector2 handle in new[] { first, second })
            {
                painter.BeginPath();
                painter.Arc(handle, 3f, 0f, 360f);
                painter.Fill();
            }
        }

        private Vector2 HandlePoint(Segment segment, Vector4 h, int handle) => handle == 1
            ? new Vector2(Mathf.Lerp(segment.X0, segment.X1, h.x), Y(h.y))
            : new Vector2(Mathf.Lerp(segment.X0, segment.X1, h.z), Y(h.w));

        /// <summary>The height for <paramref name="progress"/>: 0 near the bottom, 1 near the top, room for the overshoot either side.</summary>
        private float Y(float progress)
        {
            float height = _row.layout.height;
            float range = 1f + (2f * ActionClipEasing.Overshoot);
            float share = (progress + ActionClipEasing.Overshoot) / range;
            return height - Inset - (share * Mathf.Max(1f, height - (2f * Inset)));
        }

        private float Progress(float localY)
        {
            float height = _row.layout.height;
            float range = 1f + (2f * ActionClipEasing.Overshoot);
            float share = (height - Inset - localY) / Mathf.Max(1f, height - (2f * Inset));
            return (share * range) - ActionClipEasing.Overshoot;
        }

        /// <summary>A picked key's stretch of the lane: from its own time to its track's next key, in the lane's pixels.</summary>
        private sealed class Segment
        {
            internal Segment(ActionClipChannel channel, ActionClipKey key, float x0, float x1)
            {
                Channel = channel;
                Key = key;
                X0 = x0;
                X1 = x1;
            }

            internal ActionClipChannel Channel { get; }

            internal ActionClipKey Key { get; }

            internal float X0 { get; }

            internal float X1 { get; }
        }
    }
}
