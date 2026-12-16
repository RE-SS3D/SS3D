using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using static SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerHoldWidgets;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The timeline's key rows, as Unity's dopesheet. KEYS shows every moment the edited arm has a key on any track (the baked
    /// take's keys without a clip); under it a row per track the arm has (PATH, ELBOW, HAND, FINGERS, SHOULDER, TORSO), the
    /// picked track's lit. A click on a key picks it (a KEYS moment: every track's key there), Shift adds or takes away, and the
    /// playhead stays. A drag on empty space draws a box that picks what it covers; a click there drops the pick and picks the
    /// row's track. Dragging a picked key moves every picked key with it; the picked keys' frame has a grip at each end that
    /// scales them about the other (<see cref="ActionClip.MoveKeys"/>, <see cref="ActionClip.ScaleKeys"/>). A move or scale is one
    /// edit (<see cref="ViewerClipEdits.Begin"/>) once it has gone <see cref="ViewerGizmo.DragPixels"/>.
    /// </summary>
    internal sealed class ViewerActionKeyRows
    {
        private const float PickPixels = 8f;
        // The picked keys' frame stands this far out past its first and last key, its grips on its edges, so a press on an end
        // key picks the key and one just outside it takes the grip.
        private const float FramePad = 7f;
        private const float GripPixels = 3.5f;

        private static readonly string[] Names = { "PATH", "ELBOW", "HAND", "FINGERS", "SHOULDER", "TORSO" };

        private static readonly string[] Hues =
        {
            "ih-hue-trk-path", "ih-hue-trk-elbow", "ih-hue-trk-hand", "ih-hue-trk-fingers", "ih-hue-trk-shoulder", "ih-hue-trk-torso",
        };

        // The tracks' colours, as their USS hues (ItemHolds.uss .ih-hue-trk-*): the curve lane draws in them.
        private static readonly Color[] Colors =
        {
            new(1f, 0.737f, 0.251f), new(0.282f, 0.824f, 0.91f), new(0.745f, 0.51f, 1f),
            new(1f, 0.47f, 0.745f), new(0.47f, 0.863f, 0.55f), new(1f, 0.55f, 0.353f),
        };

        private enum Gesture
        {
            None,
            Keys,
            Box,
            Scale,
        }

        private readonly ViewerHoldSetup _setup;
        private readonly VisualElement[] _rows = new VisualElement[ActionClipArm.ChannelCount];
        private readonly Label[] _labels = new Label[ActionClipArm.ChannelCount];
        private readonly List<VisualElement>[] _trackMarks = new List<VisualElement>[ActionClipArm.ChannelCount];
        private readonly List<VisualElement> _summaryMarks = new();
        private readonly List<float> _summaryTimes = new();
        private VisualElement _summary;
        private VisualElement _frame;
        private VisualElement _box;
        private Label _readout;
        private HumanoidAction _builtAction;
        private ActionClip _builtClip;
        private ActionClipArm _builtArm;
        private int _builtVersion = -1;
        // The gesture: where it was pressed, Shift held, whether it has moved, and its edit once it has.
        private Gesture _gesture;
        private Vector2 _press;
        private bool _add;
        private bool _moved;
        private int _edit;
        // A key's press: the key's id (0: a KEYS moment), its time then, and whether it was picked already.
        private int _pressedId;
        private float _pressedTime;
        private bool _wasPicked;
        // A move or scale: every picked key's time before it, the scale's pivot and the dragged end's time.
        private Dictionary<int, float> _from;
        private float _pivot;
        private float _edge;
        // A box: the pick before it (Shift adds to it).
        private int[] _before;

        internal ViewerActionKeyRows(ViewerHoldSetup setup)
        {
            _setup = setup;
            for (int c = 0; c < _trackMarks.Length; c++)
            {
                _trackMarks[c] = new List<VisualElement>();
            }
        }

        internal bool Dragging => _gesture != Gesture.None;

        private ViewerActionStage Stage => _setup.Actions;

        private ViewerKeySelection Selection => Stage.Editor.Selection;

        /// <summary>A track's colour, as its row's.</summary>
        internal static Color TrackColor(ActionClipChannel channel) => Colors[(int)channel];

        internal void BuildLabels(VisualElement labels)
        {
            Txt(labels, "KEYS", "ih-tl__label", "ih-hue-keys");
            for (int c = 0; c < _labels.Length; c++)
            {
                _labels[c] = Txt(labels, Names[c], "ih-tl__label", "ih-tl__label--track", Hues[c]);
            }
        }

        internal void BuildRows(VisualElement lanes)
        {
            _summary = El(lanes, "ih-tl__row", "ih-hue-keys");
            _summary.pickingMode = PickingMode.Ignore;
            for (int c = 0; c < _rows.Length; c++)
            {
                _rows[c] = El(lanes, "ih-tl__row", "ih-tl__row--track", Hues[c]);
                _rows[c].pickingMode = PickingMode.Ignore;
            }

            _frame = El(lanes, "ih-tl__sel");
            El(_frame, "ih-tl__sel-grip", "ih-tl__sel-grip--from");
            El(_frame, "ih-tl__sel-grip", "ih-tl__sel-grip--to");
            _box = El(lanes, "ih-tl__box");
            _readout = Txt(lanes, string.Empty, "ih-tl__sel-readout");
            foreach (VisualElement element in new[] { _frame, _box, _readout })
            {
                element.pickingMode = PickingMode.Ignore;
                SetShown(element, false);
            }

            foreach (VisualElement grip in _frame.Children())
            {
                grip.pickingMode = PickingMode.Ignore;
            }
        }

        /// <summary>Every frame: rebuilt when the clip, its arm or the action changes; the picked keys, the picked track and the playhead's key lit.</summary>
        internal void Refresh(HumanoidAction action)
        {
            ViewerClipEditor editor = Stage.Editor;
            ActionClip clip = editor.Clip;
            ActionClipArm arm = editor.EditArm;
            if (action != _builtAction || clip != _builtClip || arm != _builtArm || (clip != null && clip.Version != _builtVersion))
            {
                Rebuild(action, clip, arm);
                Selection.Prune();
            }

            bool held = clip != null && !Stage.Playing;
            float now = Stage.Time;
            float near = ViewerClipEditor.KeyTolerance;
            for (int i = 0; i < _summaryMarks.Count; i++)
            {
                _summaryMarks[i].EnableInClassList("is-selected", clip != null && Selection.MomentPicked(_summaryTimes[i]));
                _summaryMarks[i].EnableInClassList("is-current", held && Mathf.Abs(_summaryTimes[i] - now) <= near);
            }

            ActionClipChannel picked = editor.Channel;
            for (int c = 0; c < _rows.Length; c++)
            {
                bool isPicked = clip != null && (int)picked == c;
                _rows[c].EnableInClassList("is-picked", isPicked);
                _labels[c].EnableInClassList("is-picked", isPicked);
                ActionClipTrack track = arm?.Track((ActionClipChannel)c);
                List<VisualElement> marks = _trackMarks[c];
                for (int k = 0; track != null && k < marks.Count && k < track.Keys.Count; k++)
                {
                    ActionClipKey key = track.Keys[k];
                    marks[k].EnableInClassList("is-selected", Selection.Contains(key.Id));
                    marks[k].EnableInClassList("is-current", isPicked && held && Mathf.Abs(key.Time - now) <= near);
                }
            }

            RefreshFrame(action, clip);
        }

        /// <summary>
        /// A press at <paramref name="point"/> (the lanes' pixels, <paramref name="width"/> wide), Shift held or not. True when it
        /// fell on the key rows with a clip: on a grip, a key or empty space, which then starts a scale, a move or a box.
        /// </summary>
        internal bool Down(Vector2 point, float width, bool shift)
        {
            ViewerClipEditor editor = Stage.Editor;
            ActionClipArm arm = editor.EditArm;
            HumanoidAction action = Stage.Source;
            if (editor.Clip == null || arm == null || action == null || action.Length <= 0f || width <= 0f || !OnKeyRows(point))
            {
                return false;
            }

            float perSecond = width / action.Length;
            _press = point;
            _add = shift;
            _moved = false;
            _edit = 0;
            if (!shift && Selection.Span(out float from, out float to) && to - from > 1e-4f)
            {
                bool onFrom = Mathf.Abs(point.x - ((from * perSecond) - FramePad)) <= GripPixels;
                bool onTo = Mathf.Abs(point.x - ((to * perSecond) + FramePad)) <= GripPixels;
                if (onFrom || onTo)
                {
                    _gesture = Gesture.Scale;
                    _pivot = onTo ? from : to;
                    _edge = onTo ? to : from;
                    return true;
                }
            }

            if (KeyUnder(point, perSecond, out ActionClipTrack track, out int index, out float moment))
            {
                if (track != null)
                {
                    editor.SelectChannel(track.Channel);
                }

                _pressedId = track != null ? track.Keys[index].Id : 0;
                _pressedTime = track != null ? track.Keys[index].Time : moment;
                _wasPicked = track != null ? Selection.Contains(_pressedId) : Selection.MomentPicked(moment);
                if (shift)
                {
                    PickPressed(true);
                    _gesture = Gesture.None;
                    return true;
                }

                if (!_wasPicked)
                {
                    PickPressed(false);
                }

                _gesture = Gesture.Keys;
                return true;
            }

            ActionClipChannel? row = RowAt(point);
            if (row.HasValue)
            {
                editor.SelectChannel(row.Value);
            }

            _gesture = Gesture.Box;
            _before = shift ? Selection.Snapshot() : System.Array.Empty<int>();
            return true;
        }

        /// <summary>The gesture follows the pointer: <paramref name="time"/> is the take frame under it.</summary>
        internal void Move(Vector2 point, float time)
        {
            ViewerClipEditor editor = Stage.Editor;
            ActionClip clip = editor.Clip;
            if (_gesture == Gesture.None || clip == null)
            {
                return;
            }

            if (_moved && _gesture != Gesture.Box && !editor.Edits.Owns(_edit))
            {
                // Cancelled (Esc): the keys are back; the rest of the drag does nothing.
                Close();
                return;
            }

            if (!_moved && Vector2.Distance(point, _press) < ViewerGizmo.DragPixels)
            {
                return;
            }

            if (_gesture == Gesture.Box)
            {
                _moved = true;
                DrawBox(point);
                return;
            }

            if (float.IsNaN(time))
            {
                return;
            }

            if (!_moved)
            {
                _from = Selection.Times();
                _edit = editor.Edits.Begin("the keys' time");
                _moved = true;
            }

            float gap = ViewerActionStage.FrameSeconds;
            if (_gesture == Gesture.Keys)
            {
                float moved = clip.MoveKeys(_from, time - _pressedTime, gap);
                SetReadout($"{(moved >= 0f ? "+" : string.Empty)}{moved:0.000} S");
            }
            else
            {
                float span = _edge - _pivot;
                float factor = Mathf.Abs(span) > 1e-5f ? (time - _pivot) / span : 1f;
                float used = clip.ScaleKeys(_from, _pivot, factor, gap);
                SetReadout($"X{used:0.00}  ·  {Mathf.Abs(span * used):0.000} S");
            }
        }

        /// <summary>Let go: a box picks what it covers (or, never dragged, drops the pick); a picked key clicked alone keeps only itself picked.</summary>
        internal void Up(Vector2 point)
        {
            if (_gesture == Gesture.Box && !_moved && !_add)
            {
                Selection.Clear();
            }
            else if (_gesture == Gesture.Box && _moved)
            {
                PickBox(point);
            }
            else if (_gesture == Gesture.Keys && !_moved && _wasPicked)
            {
                PickPressed(false);
            }

            Close();
        }

        /// <summary>The gesture is over: a move or scale is one undo step.</summary>
        internal void Close()
        {
            if (_moved && _gesture != Gesture.Box && Stage.Editor.Edits.Owns(_edit))
            {
                Stage.Editor.Edits.End();
            }

            _gesture = Gesture.None;
            _moved = false;
            _edit = 0;
            _from = null;
            SetShown(_box, false);
            SetShown(_readout, false);
        }

        /// <summary>A right click at <paramref name="point"/>: the key under it is picked (kept with the rest if picked already); false off the keys.</summary>
        internal bool PickForMenu(Vector2 point, float width)
        {
            HumanoidAction action = Stage.Source;
            if (Stage.Editor.Clip == null || action == null || action.Length <= 0f || width <= 0f || !OnKeyRows(point)
                || !KeyUnder(point, width / action.Length, out ActionClipTrack track, out int index, out float moment))
            {
                return false;
            }

            _pressedId = track != null ? track.Keys[index].Id : 0;
            _pressedTime = moment;
            bool picked = track != null ? Selection.Contains(_pressedId) : Selection.MomentPicked(moment);
            if (!picked)
            {
                PickPressed(false);
            }

            return true;
        }

        private void PickPressed(bool add)
        {
            if (_pressedId != 0)
            {
                Selection.Pick(_pressedId, add);
            }
            else
            {
                Selection.PickMoment(_pressedTime, add);
            }
        }

        private void PickBox(Vector2 point)
        {
            Selection.Set(_before);
            List<ActionClipChannel> channels = new();
            float top = Mathf.Min(_press.y, point.y);
            float bottom = Mathf.Max(_press.y, point.y);
            bool summary = Overlaps(_summary, top, bottom);
            ActionClipArm arm = Stage.Editor.EditArm;
            for (int c = 0; c < _rows.Length; c++)
            {
                if (arm?.Track((ActionClipChannel)c) != null && (summary || Overlaps(_rows[c], top, bottom)))
                {
                    channels.Add((ActionClipChannel)c);
                }
            }

            Selection.PickBox(TimeAt(_press.x), TimeAt(point.x), channels, true);
        }

        private void DrawBox(Vector2 point)
        {
            SetShown(_box, true);
            _box.style.left = Mathf.Min(_press.x, point.x);
            _box.style.top = Mathf.Min(_press.y, point.y);
            _box.style.width = Mathf.Abs(point.x - _press.x);
            _box.style.height = Mathf.Abs(point.y - _press.y);
        }

        private void SetReadout(string text)
        {
            SetShown(_readout, true);
            ViewerActionPanels.SetText(_readout, text);
        }

        /// <summary>The picked keys' frame over the key rows, from their first time to their last, a grip at each end.</summary>
        private void RefreshFrame(HumanoidAction action, ActionClip clip)
        {
            bool shown = clip != null && action != null && action.Length > 0f && Selection.Span(out float from, out float to) && to - from > 1e-4f;
            SetShown(_frame, shown);
            if (!shown)
            {
                return;
            }

            Selection.Span(out float start, out float end);
            VisualElement last = LastRow();
            float perSecond = _summary.layout.width / action.Length;
            _frame.style.left = (start * perSecond) - FramePad;
            _frame.style.width = ((end - start) * perSecond) + (2f * FramePad);
            _frame.style.top = _summary.layout.yMin;
            _frame.style.height = last.layout.yMax - _summary.layout.yMin;
            _frame.EnableInClassList("is-whole", Selection.WholeMoments());
            _readout.style.left = Length.Percent(start / action.Length * 100f);
            _readout.style.top = Mathf.Max(0f, _summary.layout.yMin - 14f);
        }

        private VisualElement LastRow()
        {
            for (int c = _rows.Length - 1; c >= 0; c--)
            {
                if (_rows[c].resolvedStyle.display != DisplayStyle.None)
                {
                    return _rows[c];
                }
            }

            return _summary;
        }

        private void Rebuild(HumanoidAction action, ActionClip clip, ActionClipArm arm)
        {
            _builtAction = action;
            _builtClip = clip;
            _builtArm = arm;
            _builtVersion = clip != null ? clip.Version : -1;
            _summary.Clear();
            _summaryMarks.Clear();
            _summaryTimes.Clear();
            for (int c = 0; c < _rows.Length; c++)
            {
                _rows[c].Clear();
                _trackMarks[c].Clear();
                bool shown = clip != null && arm != null && arm.Track((ActionClipChannel)c) != null;
                SetShown(_rows[c], shown);
                SetShown(_labels[c], shown);
            }

            if (action == null || action.Length <= 0f)
            {
                return;
            }

            float length = action.Length;
            if (clip == null || arm == null)
            {
                foreach (float time in action.KeyTimes())
                {
                    ViewerActionTimeline.Put(_summary, time, length, "ih-tl__key", "ih-tl__key--take");
                }

                return;
            }

            foreach (float time in arm.KeyTimes(ViewerClipEditor.KeyTolerance))
            {
                _summaryTimes.Add(time);
                _summaryMarks.Add(ViewerActionTimeline.Put(_summary, time, length, "ih-tl__key"));
            }

            for (int c = 0; c < _rows.Length; c++)
            {
                ActionClipTrack track = arm.Track((ActionClipChannel)c);
                for (int k = 0; track != null && k < track.Keys.Count; k++)
                {
                    _trackMarks[c].Add(ViewerActionTimeline.Put(_rows[c], track.Keys[k].Time, length, "ih-tl__key", "ih-tl__key--track"));
                }
            }
        }

        /// <summary>The key drawn under <paramref name="point"/>: a track's (its track and index) or a KEYS moment (track null).</summary>
        private bool KeyUnder(Vector2 point, float perSecond, out ActionClipTrack track, out int index, out float moment)
        {
            track = null;
            index = -1;
            moment = float.NaN;
            if (OnRow(_summary, point))
            {
                int nearest = Nearest(_summaryTimes, point.x, perSecond);
                moment = nearest >= 0 ? _summaryTimes[nearest] : float.NaN;
                return nearest >= 0;
            }

            ActionClipChannel? row = RowAt(point);
            track = row.HasValue ? Stage.Editor.EditArm?.Track(row.Value) : null;
            if (track == null)
            {
                return false;
            }

            List<float> times = new();
            foreach (ActionClipKey key in track.Keys)
            {
                times.Add(key.Time);
            }

            index = Nearest(times, point.x, perSecond);
            moment = index >= 0 ? track.Keys[index].Time : float.NaN;
            if (index < 0)
            {
                track = null;
            }

            return index >= 0;
        }

        /// <summary>The track whose row is under <paramref name="point"/>, if any.</summary>
        private ActionClipChannel? RowAt(Vector2 point)
        {
            for (int c = 0; c < _rows.Length; c++)
            {
                if (OnRow(_rows[c], point))
                {
                    return (ActionClipChannel)c;
                }
            }

            return null;
        }

        private bool OnKeyRows(Vector2 point) =>
            point.y >= _summary.layout.yMin - 1f && point.y <= LastRow().layout.yMax + 1f;

        private float TimeAt(float x)
        {
            HumanoidAction action = Stage.Source;
            float width = _summary.layout.width;
            return action != null && width > 0f ? Mathf.Clamp01(x / width) * action.Length : 0f;
        }

        private static bool OnRow(VisualElement row, Vector2 point) =>
            row.resolvedStyle.display != DisplayStyle.None && point.y >= row.layout.yMin - 1f && point.y <= row.layout.yMax + 1f;

        private static bool Overlaps(VisualElement row, float top, float bottom) =>
            row.resolvedStyle.display != DisplayStyle.None && bottom >= row.layout.yMin && top <= row.layout.yMax;

        /// <summary>The time in <paramref name="times"/> drawn nearest <paramref name="x"/>, within a few pixels, or -1.</summary>
        private static int Nearest(List<float> times, float x, float perSecond)
        {
            int best = -1;
            float bestPixels = PickPixels;
            for (int i = 0; i < times.Count; i++)
            {
                float pixels = Mathf.Abs((times[i] * perSecond) - x);
                if (pixels < bestPixels)
                {
                    best = i;
                    bestPixels = pixels;
                }
            }

            return best;
        }
    }
}
