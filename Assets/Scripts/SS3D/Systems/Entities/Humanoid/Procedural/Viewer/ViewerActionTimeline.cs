using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using static SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerHoldWidgets;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Actions mode's timeline, docked under the view: a ruler in seconds and take frames, a row for the marks (strike,
    /// contact), a row for the keys and one for the blends in and out, and a playhead. Pressing or dragging anywhere on the rows
    /// holds the body at that moment (<see cref="ViewerActionStage.Hold"/>); PLAY runs on from there. The keys are the clip's
    /// when the action has one (pressing a key holds there and selects it, dragging it moves it in time), else the baked take's
    /// (every bone in each), shown only.
    /// </summary>
    internal sealed class ViewerActionTimeline
    {
        private static readonly string[] SpeedLabels = { "0.1X", "0.25X", "0.5X", "1X" };

        private readonly ViewerHoldSetup _setup;
        private readonly ViewerHoldWidgets _ui;
        private readonly List<Action> _refreshers;

        private VisualElement _lanes;
        private VisualElement _ruler;
        private VisualElement _marks;
        private VisualElement _keys;
        private VisualElement _blend;
        private VisualElement _playhead;
        private readonly List<VisualElement> _keyMarks = new();
        private HumanoidAction _built;
        private ActionClip _builtClip;
        private int _builtVersion = -1;
        private int _builtKeyCount = -1;
        private bool _scrubbing;
        // The clip key being dragged in time (-1: none), and whether it has moved yet (its undo step is taken then).
        private int _draggedKey = -1;
        private bool _keyMoved;

        internal ViewerActionTimeline(ViewerHoldSetup setup, ViewerHoldWidgets ui)
        {
            _setup = setup;
            _ui = ui;
            _refreshers = ui.Refreshers;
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
            Txt(labels, "KEYS", "ih-tl__label", "ih-hue-keys");
            Txt(labels, "BLEND", "ih-tl__label", "ih-hue-blendin");

            _lanes = El(body, "ih-tl__lanes");
            _ruler = El(_lanes, "ih-tl__row", "ih-tl__row--ruler");
            _marks = El(_lanes, "ih-tl__row", "ih-hue-strike");
            _keys = El(_lanes, "ih-tl__row", "ih-hue-keys");
            _blend = El(_lanes, "ih-tl__row", "ih-hue-blendin");
            _playhead = El(_lanes, "ih-tl__playhead");
            _playhead.pickingMode = PickingMode.Ignore;
            foreach (VisualElement row in new[] { _ruler, _marks, _keys, _blend })
            {
                row.pickingMode = PickingMode.Ignore;
            }

            _lanes.RegisterCallback<PointerDownEvent>(OnPointerDown);
            _lanes.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            _lanes.RegisterCallback<PointerUpEvent>(OnPointerUp);
            _lanes.RegisterCallback<PointerCaptureOutEvent>(_ => _scrubbing = false);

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

        /// <summary>Every frame: the rows follow the action picked (rebuilt when it changes), the playhead the stage's time.</summary>
        private void Refresh()
        {
            if (!_setup.ActionsMode)
            {
                return;
            }

            HumanoidAction action = Stage.Source;
            ActionClip clip = Stage.Editor.Clip;
            if (action != _built || clip != _builtClip || (clip != null && (clip.Version != _builtVersion || clip.Arm.Keys.Count != _builtKeyCount)))
            {
                Rebuild(action);
            }

            int selected = Stage.Editor.SelectedKey;
            for (int i = 0; i < _keyMarks.Count; i++)
            {
                _keyMarks[i].EnableInClassList("is-selected", i == selected);
            }

            float share = action != null && action.Length > 0f ? Mathf.Clamp01(Stage.Time / action.Length) : 0f;
            _playhead.style.left = Length.Percent(share * 100f);
            _playhead.EnableInClassList("is-held", !Stage.Playing);
        }

        private void Rebuild(HumanoidAction action)
        {
            _built = action;
            _builtClip = Stage.Editor.Clip;
            _builtVersion = _builtClip != null ? _builtClip.Version : -1;
            _builtKeyCount = _builtClip != null ? _builtClip.Arm.Keys.Count : -1;
            _keyMarks.Clear();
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
                label.style.left = Length.Percent(tenth * 0.1f / length * 100f);
                _ruler.Add(label);
            }

            foreach (ActionMark mark in action.Marks)
            {
                VisualElement flag = Put(_marks, mark.Time, length, "ih-tl__mark");
                flag.AddToClassList(MarkHue(mark.Name));
                Label text = new(mark.Name.ToUpperInvariant()) { pickingMode = PickingMode.Ignore };
                text.AddToClassList("ih-tl__mark-label");
                flag.Add(text);
            }

            if (_builtClip != null)
            {
                foreach (ActionClipKey key in _builtClip.Arm.Keys)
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
            if (evt.button != 0)
            {
                return;
            }

            _scrubbing = true;
            _lanes.CapturePointer(evt.pointerId);
            _draggedKey = KeyUnder(evt.localPosition);
            _keyMoved = false;
            if (_draggedKey >= 0)
            {
                Stage.Hold(Stage.Editor.Clip.Arm.Keys[_draggedKey].Time);
            }
            else
            {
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

            _scrubbing = false;
            _draggedKey = -1;
        }

        /// <summary>The clip key drawn under <paramref name="point"/> (the lanes' pixels) on the keys row, or -1.</summary>
        private int KeyUnder(Vector2 point)
        {
            ActionClip clip = Stage.Editor.Clip;
            HumanoidAction action = Stage.Source;
            float width = _lanes.resolvedStyle.width;
            Rect row = _keys.layout;
            if (clip == null || action == null || action.Length <= 0f || width <= 0f || point.y < row.yMin - 2f || point.y > row.yMax + 2f)
            {
                return -1;
            }

            int best = -1;
            float bestPixels = 8f;
            List<ActionClipKey> keys = clip.Arm.Keys;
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
