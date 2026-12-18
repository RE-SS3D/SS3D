using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using static SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerHoldWidgets;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The timeline's CURVES lane, under the key rows: every track's motion over the whole clip, always, as Unity's curve view.
    /// PATH and ELBOW are their point's three axes, each turn track how far its bones have turned from the clip's start
    /// (degrees), read off the clip as the body plays it; the points share one scale and the turns another. The picked track's
    /// curves are bright, with its keys on them (a point's axes X red, Y green, Z blue). The picked keys show two handles on the
    /// curve on to their next key: dragging one gives every picked key that timing (CUSTOM), back to a preset when it lands on
    /// one (<see cref="ActionClipEasing"/>). A drag is one edit (<see cref="ViewerClipEdits.Begin"/>) once it has gone
    /// <see cref="ViewerGizmo.DragPixels"/>. A press off the handles scrubs, as the rest of the timeline does.
    /// </summary>
    internal sealed class ViewerActionCurveLane
    {
        private const float HandlePixels = 7f;
        private const float Inset = 6f;
        private const float SnapToPreset = 0.02f;
        // Pixels between two samples of the curves.
        private const float SamplePixels = 3f;
        // A stretch narrower or flatter than this on the lane takes no handles.
        private const float HandleRoom = 8f;
        // The smallest range the lane spreads over its height: metres for the points, degrees for the turns.
        private const float LeastMetres = 0.1f;
        private const float LeastDegrees = 15f;

        // The curves: PATH's x, y, z, ELBOW's x, y, z, then one a turn track.
        private const int PointSlots = 3;
        private const int Slots = 9;

        private static readonly Color GuideColor = new(1f, 1f, 1f, 0.1f);
        private static readonly Color ArmColor = new(1f, 1f, 1f, 0.45f);
        private static readonly Color[] AxisColors = { new(1f, 0.35f, 0.35f), new(0.45f, 0.9f, 0.4f), new(0.4f, 0.62f, 1f) };
        private static readonly string AxisLegend = "<color=#ff5959>X</color> <color=#73e666>Y</color> <color=#669eff>Z</color>";

        private readonly ViewerHoldSetup _setup;
        private readonly List<float[]> _samples = new();
        private readonly List<Segment> _segments = new();
        private readonly float[] _read = new float[Slots];
        private Vector3 _startSide;
        private Quaternion[] _start;
        private VisualElement _row;
        private Label _legend;
        private Label _readout;
        // What the samples were read from, and what the lane last drew.
        private ActionClip _sampledClip;
        private ActionClipArm _sampledArm;
        private int _sampledVersion = -1;
        private Vector2 _sampledSize;
        private float _sampledLength;
        private int _drawn;
        // The scales: the points' lowest and highest value, the turns' highest.
        private float _low;
        private float _high = 1f;
        private float _turned = 1f;
        // The dragged handle: its key's id, which of the two, the curve's handles at the press, where the press was, and the edit.
        private int _keyId;
        private int _handle;
        private Vector4 _startHandles;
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
            _legend = Txt(_row, string.Empty, "ih-tl__curve-legend");
            _readout = Txt(_row, string.Empty, "ih-tl__timing-readout");
            _legend.pickingMode = PickingMode.Ignore;
            _readout.pickingMode = PickingMode.Ignore;
            SetShown(_readout, false);
        }

        /// <summary>Every frame: the curves are read again when the clip, its arm or the lane's size changes, and drawn again when the pick does.</summary>
        internal void Refresh()
        {
            ViewerClipEditor editor = Stage.Editor;
            ActionClip clip = editor.Clip;
            SetShown(_row, clip != null);
            if (clip == null)
            {
                _samples.Clear();
                _segments.Clear();
                _sampledVersion = -1;
                return;
            }

            ActionClipArm arm = editor.EditArm;
            Vector2 size = new(_row.layout.width, _row.layout.height);
            float length = Length();
            if (clip != _sampledClip || arm != _sampledArm || clip.Version != _sampledVersion || size != _sampledSize
                || !Mathf.Approximately(length, _sampledLength))
            {
                _sampledClip = clip;
                _sampledArm = arm;
                _sampledVersion = clip.Version;
                _sampledSize = size;
                _sampledLength = length;
                Sample(arm, length);
                _drawn = 0;
            }

            int drawn = ((int)editor.Channel * 31) + 7;
            foreach (int id in editor.Selection.Ids)
            {
                drawn = (drawn * 17) + id;
            }

            if (drawn != _drawn)
            {
                _drawn = drawn;
                Collect(arm, length);
                SetLegend(editor.Channel);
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

            Vector2 local = point - _row.layout.position;
            float best = HandlePixels;
            foreach (Segment segment in _segments)
            {
                Vector4 h = ActionClipEasing.HandlesOf(segment.Key);
                for (int handle = 1; handle <= 2; handle++)
                {
                    float pixels = Vector2.Distance(local, HandlePoint(segment, h, handle));
                    if (pixels < best)
                    {
                        best = pixels;
                        _keyId = segment.Key.Id;
                        _handle = handle;
                        _startHandles = h;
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
            if (_keyId == 0 || editor.Clip == null)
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
            float x = Mathf.Clamp01((local.x - segment.X0) / Mathf.Max(1f, segment.X1 - segment.X0));
            float y = (Value(segment.Slot, local.y) - segment.V0) / (segment.V1 - segment.V0);
            Vector4 handles = _handle == 1
                ? new Vector4(x, y, _startHandles.z, _startHandles.w)
                : new Vector4(_startHandles.x, _startHandles.y, x, y);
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

        private float Length()
        {
            HumanoidAction action = Stage.Source;
            return action != null ? action.Length : 0f;
        }

        private static bool IsPoint(ActionClipChannel channel) => channel == ActionClipChannel.Path;

        private static int FirstSlot(ActionClipChannel channel) => channel switch
        {
            ActionClipChannel.Path => 0,
            _ => PointSlots + (int)channel - (int)ActionClipChannel.Elbow,
        };

        private static int SlotCount(ActionClipChannel channel) => IsPoint(channel) ? 3 : 1;

        private static Vector3 SideOf(PreparedClip.Arm arm, Vector3 hand, Vector3 elbow)
        {
            ActionClipElbow.TrySide(elbow, hand, arm.Pivot, arm.Reach, out Vector3 side);
            return side;
        }

        /// <summary>Every curve's value at <paramref name="time"/> into <see cref="_read"/>.</summary>
        private void Read(PreparedClip path, ActionClipArm arm, int armIndex, float time)
        {
            path.Sample(armIndex, time, out Vector3 hand, out Vector3 elbow);
            for (int axis = 0; axis < 3; axis++)
            {
                _read[axis] = hand[axis];
            }

            // The elbow as the turn tracks: how far round the arm its side has gone from the start.
            _read[FirstSlot(ActionClipChannel.Elbow)] = Vector3.Angle(_startSide, SideOf(path.Arms[armIndex], hand, elbow));

            Quaternion[] now = path.Arms[armIndex].Scratch;
            foreach (ActionClipTrack track in arm.Tracks)
            {
                if (track.HoldsPoint)
                {
                    continue;
                }

                float turned = 0f;
                for (int i = 0; i < track.Bones.Count; i++)
                {
                    int bone = track.Bones[i];
                    if (bone < now.Length && bone < _start.Length)
                    {
                        turned = Mathf.Max(turned, Quaternion.Angle(_start[bone], now[bone]));
                    }
                }

                _read[FirstSlot(track.Channel)] = turned;
            }
        }

        /// <summary>The curves over the clip, and the scales that fit them (held while a handle is dragged, so it stays under the pointer).</summary>
        private void Sample(ActionClipArm arm, float length)
        {
            _samples.Clear();
            int armIndex = Stage.Editor.ArmIndex;
            float width = _sampledSize.x;
            if (arm == null || length <= 0f || !(width > 0f) || !Stage.Editor.TryPath(out PreparedClip path))
            {
                return;
            }

            path.Sample(armIndex, 0f, out Vector3 startHand, out Vector3 startElbow);
            _startSide = SideOf(path.Arms[armIndex], startHand, startElbow);
            _start = (Quaternion[])path.Arms[armIndex].Scratch.Clone();
            int count = Mathf.Clamp(Mathf.CeilToInt(width / SamplePixels), 16, 400);
            float low = float.PositiveInfinity;
            float high = float.NegativeInfinity;
            float turned = 0f;
            for (int i = 0; i <= count; i++)
            {
                Read(path, arm, armIndex, length * i / count);
                for (int slot = 0; slot < Slots; slot++)
                {
                    if (slot < PointSlots)
                    {
                        low = Mathf.Min(low, _read[slot]);
                        high = Mathf.Max(high, _read[slot]);
                    }
                    else
                    {
                        turned = Mathf.Max(turned, _read[slot]);
                    }
                }

                _samples.Add((float[])_read.Clone());
            }

            if (_keyId == 0)
            {
                float spare = Mathf.Max(0f, LeastMetres - (high - low)) * 0.5f;
                _low = low - spare;
                _high = high + spare;
                _turned = Mathf.Max(LeastDegrees, turned);
            }
        }

        /// <summary>The picked keys' stretches on to their next, on the curve that moves most over each (a point's most changing axis).</summary>
        private void Collect(ActionClipArm arm, float length)
        {
            _segments.Clear();
            float width = _sampledSize.x;
            if (arm == null || length <= 0f || !(width > 0f) || _start == null || !Stage.Editor.TryPath(out PreparedClip path))
            {
                return;
            }

            int armIndex = Stage.Editor.ArmIndex;
            float perSecond = width / length;
            foreach ((ActionClipTrack track, int index) in Stage.Editor.Selection.Keys())
            {
                if (index + 1 >= track.Keys.Count || track.Keys[index].Ease == ActionClipEase.Hold)
                {
                    continue;
                }

                ActionClipKey key = track.Keys[index];
                float next = track.Keys[index + 1].Time;
                Read(path, arm, armIndex, key.Time);
                float[] from = (float[])_read.Clone();
                Read(path, arm, armIndex, next);
                int slot = FirstSlot(track.Channel);
                for (int axis = 1; axis < SlotCount(track.Channel); axis++)
                {
                    int other = FirstSlot(track.Channel) + axis;
                    if (Mathf.Abs(_read[other] - from[other]) > Mathf.Abs(_read[slot] - from[slot]))
                    {
                        slot = other;
                    }
                }

                Segment segment = new(key, slot, key.Time * perSecond, next * perSecond, from[slot], _read[slot]);
                if (segment.X1 - segment.X0 >= HandleRoom && Mathf.Abs(Y(slot, segment.V1) - Y(slot, segment.V0)) >= HandleRoom)
                {
                    _segments.Add(segment);
                }
            }
        }

        private void SetLegend(ActionClipChannel picked)
        {
            string name = picked.ToString().ToUpperInvariant();
            ViewerActionPanels.SetText(_legend, IsPoint(picked) ? $"{name}  {AxisLegend}" : $"{name}  TURN");
        }

        /// <summary>A curve's height on the lane: the points between their lowest and highest, the turns from none at the bottom.</summary>
        private float Y(int slot, float value)
        {
            float height = _row.layout.height;
            float share = slot < PointSlots ? (value - _low) / Mathf.Max(1e-4f, _high - _low) : value / Mathf.Max(1e-4f, _turned);
            return height - Inset - (share * Mathf.Max(1f, height - (2f * Inset)));
        }

        private float Value(int slot, float y)
        {
            float height = _row.layout.height;
            float share = (height - Inset - y) / Mathf.Max(1f, height - (2f * Inset));
            return slot < PointSlots ? _low + (share * (_high - _low)) : share * _turned;
        }

        private Vector2 HandlePoint(Segment segment, Vector4 h, int handle)
        {
            float x = handle == 1 ? h.x : h.z;
            float y = handle == 1 ? h.y : h.w;
            return new Vector2(Mathf.Lerp(segment.X0, segment.X1, x), Y(segment.Slot, Mathf.LerpUnclamped(segment.V0, segment.V1, y)));
        }

        private void Draw(MeshGenerationContext context)
        {
            float width = _row.layout.width;
            float height = _row.layout.height;
            ActionClipArm arm = Stage.Editor.EditArm;
            if (width <= 0f || height <= 0f || arm == null || _samples.Count < 2)
            {
                return;
            }

            Painter2D painter = context.painter2D;
            // A line at the points' zero (the chest's own place), when it is in range.
            if (_low < 0f && _high > 0f)
            {
                painter.lineWidth = 1f;
                painter.strokeColor = GuideColor;
                painter.BeginPath();
                painter.MoveTo(new Vector2(0f, Y(0, 0f)));
                painter.LineTo(new Vector2(width, Y(0, 0f)));
                painter.Stroke();
            }

            ActionClipChannel picked = Stage.Editor.Channel;
            foreach (ActionClipTrack track in arm.Tracks)
            {
                if (track.Channel != picked)
                {
                    DrawTrack(painter, track, width, false);
                }
            }

            ActionClipTrack lit = arm.Track(picked);
            if (lit != null)
            {
                DrawTrack(painter, lit, width, true);
            }

            DrawHandles(painter);
        }

        /// <summary>A track's curves; bright with its keys on them when picked, faint otherwise; its picked keys white either way.</summary>
        private void DrawTrack(Painter2D painter, ActionClipTrack track, float width, bool lit)
        {
            Color color = ViewerActionKeyRows.TrackColor(track.Channel);
            for (int axis = 0; axis < SlotCount(track.Channel); axis++)
            {
                int slot = FirstSlot(track.Channel) + axis;
                Color line = lit && track.HoldsPoint ? AxisColors[axis] : color;
                line.a = lit ? 1f : 0.45f;
                painter.lineWidth = lit ? 2f : 1f;
                painter.strokeColor = line;
                painter.BeginPath();
                for (int i = 0; i < _samples.Count; i++)
                {
                    Vector2 at = new(width * i / (_samples.Count - 1), Y(slot, _samples[i][slot]));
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
                foreach (ActionClipKey key in track.Keys)
                {
                    bool selected = Stage.Editor.Selection.Contains(key.Id);
                    if (!lit && !selected)
                    {
                        continue;
                    }

                    float share = Mathf.Clamp01(key.Time / Mathf.Max(1e-4f, _sampledLength));
                    float value = _samples[Mathf.RoundToInt(share * (_samples.Count - 1))][slot];
                    painter.fillColor = selected ? Color.white : line;
                    painter.BeginPath();
                    painter.Arc(new Vector2(share * width, Y(slot, value)), selected ? 3f : 2.5f, 0f, 360f);
                    painter.Fill();
                }
            }
        }

        private void DrawHandles(Painter2D painter)
        {
            foreach (Segment segment in _segments)
            {
                Vector4 h = ActionClipEasing.HandlesOf(segment.Key);
                Vector2 first = HandlePoint(segment, h, 1);
                Vector2 second = HandlePoint(segment, h, 2);
                painter.lineWidth = 1f;
                painter.strokeColor = ArmColor;
                painter.BeginPath();
                painter.MoveTo(new Vector2(segment.X0, Y(segment.Slot, segment.V0)));
                painter.LineTo(first);
                painter.MoveTo(new Vector2(segment.X1, Y(segment.Slot, segment.V1)));
                painter.LineTo(second);
                painter.Stroke();
                painter.fillColor = Color.white;
                foreach (Vector2 handle in new[] { first, second })
                {
                    painter.BeginPath();
                    painter.Arc(handle, 3f, 0f, 360f);
                    painter.Fill();
                }
            }
        }

        /// <summary>A picked key's stretch of the lane: from its own time to its track's next key, on one curve.</summary>
        private sealed class Segment
        {
            internal Segment(ActionClipKey key, int slot, float x0, float x1, float v0, float v1)
            {
                Key = key;
                Slot = slot;
                X0 = x0;
                X1 = x1;
                V0 = v0;
                V1 = v1;
            }

            internal ActionClipKey Key { get; }

            internal int Slot { get; }

            internal float X0 { get; }

            internal float X1 { get; }

            internal float V0 { get; }

            internal float V1 { get; }
        }
    }
}
