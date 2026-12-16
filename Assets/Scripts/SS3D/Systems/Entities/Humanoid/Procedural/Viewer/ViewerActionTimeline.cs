using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using static SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerHoldWidgets;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Actions mode's timeline, docked under the view: a ruler in seconds and take frames, a row for the marks (strike,
    /// contact), the clip's speed curve (<see cref="ViewerActionSpeedCurve"/>), a STRETCH row, a row for the keys and one for the
    /// blends in and out, and a playhead. Pressing or dragging anywhere
    /// on the rows holds the body at that moment (<see cref="ViewerActionStage.Hold"/>); PLAY runs on from there. The keys are the
    /// clip's edited arm's when the action has one (pressing a key holds there and selects it, dragging it moves it in time), else
    /// the baked take's (every bone in each), shown only. With a clip, a mark's flag drags to a new time, and dragging across the
    /// STRETCH row picks a stretch of keys whose time the head's STRETCH choices change (<see cref="ViewerClipTiming"/>).
    /// </summary>
    internal sealed class ViewerActionTimeline
    {
        private static readonly string[] SpeedLabels = { "0.1X", "0.25X", "0.5X", "1X" };

        private readonly ViewerHoldSetup _setup;
        private readonly ViewerHoldWidgets _ui;
        private readonly List<Action> _refreshers;
        private readonly ViewerActionSpeedCurve _curve;

        private VisualElement _lanes;
        private VisualElement _ruler;
        private VisualElement _marks;
        private VisualElement _range;
        private VisualElement _rangeBand;
        private Label _rangeLabel;
        private VisualElement _keys;
        private VisualElement _blend;
        private VisualElement _playhead;
        private readonly List<VisualElement> _keyMarks = new();
        private readonly List<VisualElement> _markFlags = new();
        private HumanoidAction _built;
        private ActionClip _builtClip;
        private int _builtVersion = -1;
        private int _builtKeyCount = -1;
        private ActionClipArm _builtArm;
        private bool _scrubbing;
        // The clip key being dragged in time (-1: none), and whether it has moved yet (its undo step is taken then).
        private int _draggedKey = -1;
        private bool _keyMoved;
        // A mark's flag being dragged (-1: none), and the stretch being dragged out on the SPEED row (NaN: none).
        private int _draggedMark = -1;
        private float _rangeStart = float.NaN;
        private float _rangeEnd = float.NaN;

        internal ViewerActionTimeline(ViewerHoldSetup setup, ViewerHoldWidgets ui)
        {
            _setup = setup;
            _ui = ui;
            _refreshers = ui.Refreshers;
            _curve = new ViewerActionSpeedCurve(setup);
        }

        private ViewerActionStage Stage => _setup.Actions;

        internal void Build(VisualElement dock)
        {
            VisualElement plate = El(dock, "ih-plate", "ih-timeline");
            _refreshers.Add(() => SetShown(plate, _setup.ActionsMode));
            BuildHead(plate);

            VisualElement body = El(plate, "ih-tl__body");
            VisualElement labels = El(body, "ih-tl__labels");
            Txt(labels, string.Empty, "ih-tl__label", "ih-tl__label--ruler");
            Txt(labels, "MARKS", "ih-tl__label", "ih-hue-strike");
            Txt(labels, "SPEED", "ih-tl__label", "ih-tl__label--curve", "ih-hue-curve");
            Txt(labels, "STRETCH", "ih-tl__label", "ih-hue-speed");
            Txt(labels, "KEYS", "ih-tl__label", "ih-hue-keys");
            Txt(labels, "BLEND", "ih-tl__label", "ih-hue-blendin");

            _lanes = El(body, "ih-tl__lanes");
            _ruler = El(_lanes, "ih-tl__row", "ih-tl__row--ruler");
            _marks = El(_lanes, "ih-tl__row", "ih-hue-strike");
            _curve.Build(_lanes);
            _range = El(_lanes, "ih-tl__row", "ih-tl__row--range", "ih-hue-speed");
            _rangeBand = El(_range, "ih-tl__span", "ih-tl__span--range");
            _rangeBand.pickingMode = PickingMode.Ignore;
            _rangeLabel = Txt(_rangeBand, string.Empty, "ih-tl__range-label");
            _rangeLabel.pickingMode = PickingMode.Ignore;
            _keys = El(_lanes, "ih-tl__row", "ih-hue-keys");
            _blend = El(_lanes, "ih-tl__row", "ih-hue-blendin");
            _playhead = El(_lanes, "ih-tl__playhead");
            _playhead.pickingMode = PickingMode.Ignore;
            foreach (VisualElement row in new[] { _ruler, _marks, _range, _keys, _blend })
            {
                row.pickingMode = PickingMode.Ignore;
            }

            _lanes.RegisterCallback<PointerDownEvent>(OnPointerDown);
            _lanes.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            _lanes.RegisterCallback<PointerUpEvent>(OnPointerUp);
            _lanes.RegisterCallback<PointerCaptureOutEvent>(_ =>
            {
                _scrubbing = false;
                if (_curve.Dragging)
                {
                    _curve.Up();
                }
            });

            _refreshers.Add(Refresh);
        }

        private void BuildHead(VisualElement plate)
        {
            VisualElement head = El(plate, "ih-tl__head");
            Label name = Txt(head, string.Empty, "ih-tl__name", "ih-tint-text");
            string nameHue = null;
            Label play = Btn(head, "PLAY", () => Stage.TogglePlay(), "ih-btn--bar", "ih-btn--primary", "ih-tl__play");
            Btn(head, "|<", () => Stage.Hold(0f), "ih-btn--bar", "ih-hue-step");
            Btn(head, "<", () => Stage.StepFrame(-1), "ih-btn--bar", "ih-hue-step");
            Btn(head, ">", () => Stage.StepFrame(1), "ih-btn--bar", "ih-hue-step");
            Label loop = Btn(head, "LOOP", () => Stage.Loop = !Stage.Loop, "ih-btn--bar", "ih-btn--toggle", "ih-hue-loop");
            VisualElement speed = El(head, "ih-tl__group");
            Txt(speed, "SPEED", "ih-cap", "ih-hue-speed");
            string[] speedHues = new string[SpeedLabels.Length];
            Array.Fill(speedHues, "ih-hue-speed");
            _ui.Segmented(speed, SpeedLabels, () => Stage.SpeedIndex, index => Stage.SetSpeed(index), speedHues, "ih-seg--small");
            BuildStretch(head);
            Spacer(head);
            Label readout = Txt(head, string.Empty, "ih-tl__time");
            _refreshers.Add(() =>
            {
                ViewerActionPanels.SetText(name, Stage.Selected.Label);
                if (nameHue != Stage.Selected.Hue)
                {
                    if (nameHue != null)
                    {
                        head.RemoveFromClassList(nameHue);
                    }

                    nameHue = Stage.Selected.Hue;
                    head.AddToClassList(nameHue);
                }
                ViewerActionPanels.SetText(play, Stage.Playing ? "HOLD" : "PLAY");
                loop.EnableInClassList("is-on", Stage.Loop);
                HumanoidAction action = Stage.Source;
                float length = action != null ? action.Length : 0f;
                int frame = Mathf.RoundToInt(Stage.Time / ViewerActionStage.FrameSeconds);
                ViewerActionPanels.SetText(readout, $"{Stage.Time:0.000} / {length:0.000} S   F {frame}");
            });
        }

        /// <summary>The picked stretch's new time: a share of its time now, quick choices or typed, and CLEAR.</summary>
        private void BuildStretch(VisualElement head)
        {
            ViewerClipTiming timing = Stage.Editor.Timing;
            VisualElement group = El(head, "ih-tl__group", "ih-hue-speed");
            Txt(group, "STRETCH TIME", "ih-cap", "ih-hue-speed");
            VisualElement row = El(group, "ih-tl__stretch-row");
            foreach (float factor in ViewerClipTiming.Factors)
            {
                float chosen = factor;
                Btn(row, $"X{factor:0.##}", () => timing.RetimeRange(chosen), "ih-btn--bar", "ih-hue-speed");
            }

            _ui.Number(row, string.Empty, "ih-act-num", () => timing.Factor, value => timing.Factor = Mathf.Clamp(value, 0.05f, 10f), "0.00");
            Btn(row, "APPLY", () => timing.RetimeRange(timing.Factor), "ih-btn--bar", "ih-btn--primary");
            Btn(row, "CLEAR", timing.ClearRange, "ih-btn--bar", "ih-hue-revert");
            _refreshers.Add(() => SetShown(group, timing.HasRange && Stage.Editor.Clip != null));
        }

        /// <summary>Every frame: the rows follow the action picked (rebuilt when it changes), the playhead the stage's time.</summary>
        private void Refresh()
        {
            if (!_setup.ActionsMode)
            {
                return;
            }

            HumanoidAction action = Stage.Source;
            ActionClip clip = Stage.Editor.Clip;
            ActionClipArm arm = Stage.Editor.EditArm;
            if (action != _built || clip != _builtClip || arm != _builtArm
                || (clip != null && (clip.Version != _builtVersion || arm.Keys.Count != _builtKeyCount)))
            {
                Rebuild(action);
            }

            int selected = Stage.Editor.SelectedKey;
            ViewerClipTiming timing = Stage.Editor.Timing;
            for (int i = 0; i < _keyMarks.Count; i++)
            {
                _keyMarks[i].EnableInClassList("is-selected", i == selected);
                _keyMarks[i].EnableInClassList("is-ranged", arm != null && i < arm.Keys.Count && timing.InRange(arm.Keys[i].Time));
            }

            RefreshRange(action, timing);
            _curve.Refresh();

            float share = action != null && action.Length > 0f ? Mathf.Clamp01(Stage.Time / action.Length) : 0f;
            _playhead.style.left = Length.Percent(share * 100f);
            _playhead.EnableInClassList("is-held", !Stage.Playing);
        }

        private void Rebuild(HumanoidAction action)
        {
            _built = action;
            _builtClip = Stage.Editor.Clip;
            _builtArm = Stage.Editor.EditArm;
            _builtVersion = _builtClip != null ? _builtClip.Version : -1;
            _builtKeyCount = _builtArm != null ? _builtArm.Keys.Count : -1;
            _keyMarks.Clear();
            _markFlags.Clear();
            _keys.EnableInClassList("is-clip", _builtClip != null);
            _ruler.Clear();
            _marks.Clear();
            _keys.Clear();
            _blend.Clear();
            if (action == null || action.Length <= 0f)
            {
                return;
            }

            float length = action.Length;
            // The ruler: a tick every take frame, labelled every tenth of a second.
            int frames = Mathf.FloorToInt(length / ViewerActionStage.FrameSeconds);
            for (int f = 0; f <= frames; f++)
            {
                float time = f * ViewerActionStage.FrameSeconds;
                VisualElement tick = Put(_ruler, time, length, "ih-tl__tick");
                tick.EnableInClassList("is-major", f % 3 == 0);
            }

            for (int tenth = 0; tenth * 0.1f <= length + 0.0001f; tenth++)
            {
                Label label = new($"{tenth * 0.1f:0.0}") { pickingMode = PickingMode.Ignore };
                label.AddToClassList("ih-tl__ruler-label");
                float at = tenth * 0.1f / length;
                if (at > 0.97f)
                {
                    // A number at the very end sits inside it, not past the panel.
                    label.AddToClassList("ih-tl__ruler-label--end");
                    label.style.right = 0;
                }
                else
                {
                    label.style.left = Length.Percent(at * 100f);
                }
                _ruler.Add(label);
            }

            foreach (ActionMark mark in action.Marks)
            {
                VisualElement flag = Put(_marks, mark.Time, length, "ih-tl__mark");
                flag.AddToClassList(MarkHue(mark.Name));
                flag.EnableInClassList("is-draggable", _builtClip != null && _builtClip.HasTiming);
                _markFlags.Add(flag);
                Label text = new(mark.Name.ToUpperInvariant()) { pickingMode = PickingMode.Ignore };
                text.AddToClassList("ih-tl__mark-label");
                flag.Add(text);
            }

            if (_builtArm != null)
            {
                foreach (ActionClipKey key in _builtArm.Keys)
                {
                    _keyMarks.Add(Put(_keys, key.Time, length, "ih-tl__key"));
                }
            }
            else
            {
                foreach (float time in action.KeyTimes())
                {
                    Put(_keys, time, length, "ih-tl__key", "ih-tl__key--take");
                }
            }

            // The blend in from the start, the blend out from its start to its end (or the action's).
            Span(_blend, 0f, Mathf.Min(action.BlendInSeconds, length), length, "ih-tl__span--in");
            Span(_blend, action.BlendOutStart, Mathf.Min(action.BlendOutStart + action.BlendOutSeconds, length), length, "ih-tl__span--out");
        }

        /// <summary>The SPEED row's band: the stretch being dragged out, else the picked one, with its length.</summary>
        private void RefreshRange(HumanoidAction action, ViewerClipTiming timing)
        {
            bool dragging = !float.IsNaN(_rangeStart);
            float from = dragging ? Mathf.Min(_rangeStart, _rangeEnd) : timing.RangeFrom;
            float to = dragging ? Mathf.Max(_rangeStart, _rangeEnd) : timing.RangeTo;
            bool shown = action != null && action.Length > 0f && (dragging || timing.HasRange) && to > from;
            SetShown(_rangeBand, shown);
            if (!shown)
            {
                return;
            }

            _rangeBand.style.left = Length.Percent(from / action.Length * 100f);
            _rangeBand.style.width = Length.Percent((to - from) / action.Length * 100f);
            _rangeBand.EnableInClassList("is-dragging", dragging);
            ViewerActionPanels.SetText(_rangeLabel, $"{to - from:0.000} S");
        }

        /// <summary>A mark's colour, the same on the timeline and in the inspector: the strike red, a contact green, a release blue.</summary>
        internal static string MarkHue(string markName) => markName switch
        {
            HumanoidAction.StrikeMark => "ih-hue-strike",
            HumanoidAction.ContactMark => "ih-hue-contact",
            HumanoidAction.ReleaseMark => "ih-hue-release",
            _ => "ih-hue-timing",
        };

        private static VisualElement Put(VisualElement row, float time, float length, params string[] cls)
        {
            VisualElement element = El(row, cls);
            element.pickingMode = PickingMode.Ignore;
            element.style.left = Length.Percent(time / length * 100f);
            return element;
        }

        private static void Span(VisualElement row, float from, float to, float length, string cls)
        {
            if (to <= from)
            {
                return;
            }

            VisualElement span = El(row, "ih-tl__span", cls);
            span.pickingMode = PickingMode.Ignore;
            span.style.left = Length.Percent(from / length * 100f);
            span.style.width = Length.Percent((to - from) / length * 100f);
        }

        // Scrubbing --------------------------------------------------------------------------------------------------------

        private void OnPointerDown(PointerDownEvent evt)
        {
            if (_curve.Owns(evt.localPosition) && Stage.Editor.Clip != null)
            {
                _curve.Down(evt.localPosition, evt.button);
                if (_curve.Dragging)
                {
                    _scrubbing = true;
                    _lanes.CapturePointer(evt.pointerId);
                }

                evt.StopPropagation();
                return;
            }

            if (evt.button != 0)
            {
                return;
            }

            _scrubbing = true;
            _lanes.CapturePointer(evt.pointerId);
            _draggedKey = KeyUnder(evt.localPosition);
            _draggedMark = _draggedKey < 0 ? MarkUnder(evt.localPosition) : -1;
            _keyMoved = false;
            if (_draggedKey < 0 && _draggedMark < 0 && OnRow(_range, evt.localPosition) && Stage.Editor.Clip != null)
            {
                // Dragging across the SPEED row picks a stretch of keys.
                _rangeStart = _rangeEnd = TimeAt(evt.localPosition.x);
            }
            else if (_draggedKey >= 0)
            {
                Stage.Hold(Stage.Editor.EditArm.Keys[_draggedKey].Time);
            }
            else if (_draggedMark < 0)
            {
                // A mark's flag follows the pointer and moves when let go; anywhere else scrubs.
                Scrub(evt.localPosition.x);
            }

            evt.StopPropagation();
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            if (!_scrubbing || !_lanes.HasPointerCapture(evt.pointerId))
            {
                return;
            }

            if (_curve.Dragging)
            {
                _curve.Move(evt.localPosition);
                return;
            }

            if (!float.IsNaN(_rangeStart))
            {
                _rangeEnd = TimeAt(evt.localPosition.x);
                return;
            }

            if (_draggedMark >= 0)
            {
                HumanoidAction action = Stage.Source;
                float markTime = SnappedTime(evt.localPosition.x);
                if (action != null && !float.IsNaN(markTime) && _draggedMark < _markFlags.Count)
                {
                    _markFlags[_draggedMark].style.left = Length.Percent(markTime / action.Length * 100f);
                    _keyMoved = true;
                }

                return;
            }

            if (_draggedKey < 0)
            {
                Scrub(evt.localPosition.x);
                return;
            }

            float time = SnappedTime(evt.localPosition.x);
            if (float.IsNaN(time) || Mathf.Abs(time - Stage.Time) < 1e-4f)
            {
                return;
            }

            if (!_keyMoved)
            {
                Stage.Editor.BeginKeyDrag();
                _keyMoved = true;
            }

            Stage.Editor.MoveKey(_draggedKey, time);
        }

        private void OnPointerUp(PointerUpEvent evt)
        {
            if (_lanes.HasPointerCapture(evt.pointerId))
            {
                _lanes.ReleasePointer(evt.pointerId);
            }

            if (_curve.Dragging)
            {
                _curve.Up();
                _scrubbing = false;
                return;
            }

            if (!float.IsNaN(_rangeStart))
            {
                ViewerClipTiming timing = Stage.Editor.Timing;
                if (Mathf.Abs(_rangeEnd - _rangeStart) < ViewerActionStage.FrameSeconds)
                {
                    timing.ClearRange();
                }
                else
                {
                    timing.SelectRange(_rangeStart, _rangeEnd);
                }
            }
            else if (_draggedMark >= 0 && _keyMoved)
            {
                float time = SnappedTime(evt.localPosition.x);
                if (!float.IsNaN(time))
                {
                    Stage.Editor.Timing.MoveMark(_draggedMark, time);
                }
            }

            _scrubbing = false;
            _draggedKey = -1;
            _draggedMark = -1;
            _rangeStart = _rangeEnd = float.NaN;
        }

        private bool OnRow(VisualElement row, Vector2 point) => point.y >= row.layout.yMin - 1f && point.y <= row.layout.yMax + 1f;

        /// <summary>The clip's mark flag under <paramref name="point"/> on the marks row (a clip with its own timing), or -1.</summary>
        private int MarkUnder(Vector2 point)
        {
            ActionClip clip = Stage.Editor.Clip;
            HumanoidAction action = Stage.Source;
            float width = _lanes.resolvedStyle.width;
            if (clip == null || !clip.HasTiming || action == null || action.Length <= 0f || width <= 0f || !OnRow(_marks, point))
            {
                return -1;
            }

            int best = -1;
            float bestPixels = 8f;
            for (int i = 0; i < clip.Marks.Count; i++)
            {
                float pixels = Mathf.Abs((clip.Marks[i].Time / action.Length * width) - point.x);
                if (pixels < bestPixels)
                {
                    best = i;
                    bestPixels = pixels;
                }
            }

            return best;
        }

        /// <summary>The moment under <paramref name="x"/>, not snapped; 0 without an action.</summary>
        private float TimeAt(float x)
        {
            HumanoidAction action = Stage.Source;
            float width = _lanes.resolvedStyle.width;
            return action != null && width > 0f ? Mathf.Clamp01(x / width) * action.Length : 0f;
        }

        /// <summary>The clip key drawn under <paramref name="point"/> (the lanes' pixels) on the keys row, or -1.</summary>
        private int KeyUnder(Vector2 point)
        {
            ActionClipArm arm = Stage.Editor.EditArm;
            HumanoidAction action = Stage.Source;
            float width = _lanes.resolvedStyle.width;
            Rect row = _keys.layout;
            if (arm == null || action == null || action.Length <= 0f || width <= 0f || point.y < row.yMin - 2f || point.y > row.yMax + 2f)
            {
                return -1;
            }

            int best = -1;
            float bestPixels = 8f;
            List<ActionClipKey> keys = arm.Keys;
            for (int i = 0; i < keys.Count; i++)
            {
                float pixels = Mathf.Abs((keys[i].Time / action.Length * width) - point.x);
                if (pixels < bestPixels)
                {
                    best = i;
                    bestPixels = pixels;
                }
            }

            return best;
        }

        /// <summary>The moment under <paramref name="x"/>, snapped to a take frame; NaN without an action.</summary>
        private float SnappedTime(float x)
        {
            HumanoidAction action = Stage.Source;
            float width = _lanes.resolvedStyle.width;
            if (action == null || width <= 0f)
            {
                return float.NaN;
            }

            float time = Mathf.Clamp01(x / width) * action.Length;
            return Mathf.Round(time / ViewerActionStage.FrameSeconds) * ViewerActionStage.FrameSeconds;
        }

        /// <summary>Holds the body at the moment under <paramref name="x"/> (the lanes' own pixels), snapped to a take frame.</summary>
        private void Scrub(float x)
        {
            float time = SnappedTime(x);
            if (!float.IsNaN(time))
            {
                Stage.Hold(time);
            }
        }
    }
}
