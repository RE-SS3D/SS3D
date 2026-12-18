using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using static SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerHoldWidgets;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Actions mode's timeline, docked under the view: a ruler in seconds and take frames, a row for the marks (strike,
    /// contact), the clip's speed curve (<see cref="ViewerActionSpeedCurve"/>), the key rows (KEYS and a row per track, picked,
    /// moved and scaled as Unity's dopesheet, <see cref="ViewerActionKeyRows"/>), the picked keys' timing curves
    /// (<see cref="ViewerActionCurveLane"/>), a row for the blends in and out, and a playhead. Pressing or dragging on the ruler,
    /// the marks, the curves off their handles or the blends holds the body at that moment (<see cref="ViewerActionStage.Hold"/>);
    /// PLAY runs on from there. Without a clip the KEYS row shows the baked take's keys (every bone in each), shown only, and
    /// scrubs too. With a clip, a mark's flag drags to a new time; a right click on a key opens its menu (<see cref="ViewerKeyMenu"/>);
    /// the head's CURVE sets the picked keys' timing, and STRETCH TIME plays picked whole moments faster or slower
    /// (<see cref="ViewerClipTiming"/>).
    /// </summary>
    internal sealed class ViewerActionTimeline
    {
        private static readonly string[] SpeedLabels = { "0.1X", "0.25X", "0.5X", "1X" };

        private readonly ViewerHoldSetup _setup;
        private readonly ViewerHoldWidgets _ui;
        private readonly List<Action> _refreshers;
        private readonly ViewerActionSpeedCurve _curve;
        private readonly ViewerActionKeyRows _keyRows;
        private readonly ViewerActionCurveLane _curves;
        private readonly ViewerKeyMenu _menu;

        private VisualElement _lanes;
        private VisualElement _ruler;
        private VisualElement _marks;
        private VisualElement _blend;
        private VisualElement _playhead;
        private readonly List<VisualElement> _markFlags = new();
        private HumanoidAction _built;
        private ActionClip _builtClip;
        private int _builtVersion = -1;
        private bool _scrubbing;
        // A mark's flag being dragged (-1: none), whether it has moved yet and where the press was.
        private int _draggedMark = -1;
        private bool _markMoved;
        private float _pressX;

        internal ViewerActionTimeline(ViewerHoldSetup setup, ViewerHoldWidgets ui)
        {
            _setup = setup;
            _ui = ui;
            _refreshers = ui.Refreshers;
            _curve = new ViewerActionSpeedCurve(setup);
            _keyRows = new ViewerActionKeyRows(setup);
            _curves = new ViewerActionCurveLane(setup);
            _menu = new ViewerKeyMenu(setup);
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
            _keyRows.BuildLabels(labels);
            _curves.BuildLabel(labels);
            Txt(labels, "BLEND", "ih-tl__label", "ih-hue-blendin");

            _lanes = El(body, "ih-tl__lanes");
            _ruler = El(_lanes, "ih-tl__row", "ih-tl__row--ruler");
            _marks = El(_lanes, "ih-tl__row", "ih-hue-strike");
            _curve.Build(_lanes);
            _keyRows.BuildRows(_lanes);
            _curves.BuildRow(_lanes);
            _blend = El(_lanes, "ih-tl__row", "ih-hue-blendin");
            _playhead = El(_lanes, "ih-tl__playhead");
            _playhead.pickingMode = PickingMode.Ignore;
            foreach (VisualElement row in new[] { _ruler, _marks, _blend })
            {
                row.pickingMode = PickingMode.Ignore;
            }

            _lanes.RegisterCallback<PointerDownEvent>(OnPointerDown);
            _lanes.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            _lanes.RegisterCallback<PointerUpEvent>(OnPointerUp);
            _lanes.RegisterCallback<PointerCaptureOutEvent>(_ =>
            {
                // The pointer went elsewhere (or was let go): only a key's drag closes here, the release itself does the rest.
                _scrubbing = false;
                if (_curve.Dragging)
                {
                    _curve.Up();
                }

                _curves.Up();
                _keyRows.Close();
            });

            _menu.Build(plate);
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
            BuildCurve(head);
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
                // The clip's end can fall between two frames: it reads with its fraction.
                float frame = Stage.Time / ViewerActionStage.FrameSeconds;
                ViewerActionPanels.SetText(readout, $"{Stage.Time:0.000} / {length:0.000} S   F {frame:0.#}");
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

        /// <summary>The picked keys' timing curve: the presets, the one they share lit.</summary>
        private void BuildCurve(VisualElement head)
        {
            ViewerKeySelection selection = Stage.Editor.Selection;
            VisualElement group = El(head, "ih-tl__group", "ih-hue-pick");
            Txt(group, "CURVE", "ih-cap", "ih-hue-pick");
            VisualElement row = El(group, "ih-tl__stretch-row");
            Label[] buttons = new Label[ViewerKeyMenu.Eases.Length];
            for (int i = 0; i < buttons.Length; i++)
            {
                ActionClipEase ease = ViewerKeyMenu.Eases[i];
                buttons[i] = Btn(row, ViewerKeyMenu.Labels[i], () => selection.SetEase(ease), "ih-btn--bar", "ih-btn--toggle", "ih-hue-pick");
            }

            _refreshers.Add(() =>
            {
                bool shown = selection.Any && Stage.Editor.Clip != null;
                SetShown(group, shown);
                ActionClipEase? shared = shown ? selection.SharedEase() : null;
                for (int i = 0; i < buttons.Length; i++)
                {
                    buttons[i].EnableInClassList("is-on", shared == ViewerKeyMenu.Eases[i]);
                }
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
            if (action != _built || clip != _builtClip || (clip != null && clip.Version != _builtVersion))
            {
                Rebuild(action);
            }

            _keyRows.Refresh(action);
            _curves.Refresh();
            _curve.Refresh();

            float share = action != null && action.Length > 0f ? Mathf.Clamp01(Stage.Time / action.Length) : 0f;
            _playhead.style.left = Length.Percent(share * 100f);
            _playhead.EnableInClassList("is-held", !Stage.Playing);
        }

        private void Rebuild(HumanoidAction action)
        {
            _built = action;
            _builtClip = Stage.Editor.Clip;
            _builtVersion = _builtClip != null ? _builtClip.Version : -1;
            _markFlags.Clear();
            _ruler.Clear();
            _marks.Clear();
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

        /// <summary>A mark at <paramref name="time"/> along a row <paramref name="length"/> seconds long.</summary>
        internal static VisualElement Put(VisualElement row, float time, float length, params string[] cls)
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
            _menu.Close();
            float width = _lanes.resolvedStyle.width;
            if (_curve.Owns(evt.localPosition) && Stage.Editor.Clip != null)
            {
                if (evt.button == 1 && _curve.PickForMenu(evt.localPosition))
                {
                    _menu.Show(_lanes.LocalToWorld(evt.localPosition), () => _curve.PickedEase, _curve.SetPickedEase, _curve.RemovePicked);
                }

                _curve.Down(evt.localPosition, evt.button);
                if (_curve.Dragging)
                {
                    _scrubbing = true;
                    _lanes.CapturePointer(evt.pointerId);
                }

                evt.StopPropagation();
                return;
            }

            if (evt.button == 1)
            {
                // A right click on a key picks it and opens its menu.
                ViewerKeySelection selection = Stage.Editor.Selection;
                if (_keyRows.PickForMenu(evt.localPosition, width))
                {
                    float clicked = _keyRows.PressedTime;
                    _menu.Show(_lanes.LocalToWorld(evt.localPosition), selection.SharedEase, ease => selection.SetEase(ease), selection.Delete,
                        selection.Count >= 2 ? () => selection.Merge(clicked) : null);
                    evt.StopPropagation();
                }

                return;
            }

            if (evt.button != 0)
            {
                return;
            }

            _scrubbing = true;
            _lanes.CapturePointer(evt.pointerId);
            _pressX = evt.localPosition.x;
            _markMoved = false;
            _draggedMark = -1;
            // Shift as the viewer's keys read it too (a pointer event's modifiers can miss an Input System keyboard).
            bool shift = evt.shiftKey || (Keyboard.current != null && Keyboard.current.shiftKey.isPressed);
            if (_keyRows.Down(evt.localPosition, width, shift) || _curves.Down(evt.localPosition))
            {
                evt.StopPropagation();
                return;
            }

            // A mark's flag follows the pointer and moves when let go; anywhere else scrubs.
            _draggedMark = MarkUnder(evt.localPosition);
            if (_draggedMark < 0)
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

            if (_curve.Dragging)
            {
                _curve.Move(evt.localPosition);
                return;
            }

            if (_keyRows.Dragging)
            {
                _keyRows.Move(evt.localPosition, SnappedTime(evt.localPosition.x));
                return;
            }

            if (_curves.Dragging)
            {
                _curves.Move(evt.localPosition);
                return;
            }

            if (_draggedMark >= 0)
            {
                HumanoidAction action = Stage.Source;
                float markTime = SnappedTime(evt.localPosition.x);
                if (!_markMoved && Mathf.Abs(evt.localPosition.x - _pressX) < ViewerGizmo.DragPixels)
                {
                    return;
                }

                if (action != null && !float.IsNaN(markTime) && _draggedMark < _markFlags.Count)
                {
                    _markFlags[_draggedMark].style.left = Length.Percent(markTime / action.Length * 100f);
                    _markMoved = true;
                }

                return;
            }

            Scrub(evt.localPosition.x);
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

            if (_keyRows.Dragging)
            {
                _keyRows.Up(evt.localPosition);
            }
            else if (_curves.Dragging)
            {
                _curves.Up();
            }
            else if (_draggedMark >= 0 && _markMoved)
            {
                float time = SnappedTime(evt.localPosition.x);
                if (!float.IsNaN(time))
                {
                    Stage.Editor.Timing.MoveMark(_draggedMark, time);
                }
            }

            EndDrag();
        }

        /// <summary>The drag is over.</summary>
        private void EndDrag()
        {
            _keyRows.Close();
            _curves.Up();
            _scrubbing = false;
            _draggedMark = -1;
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

        /// <summary>
        /// The frame under <paramref name="x"/> (the clip's end counting as one); NaN without an action. Keys sit on frames, so
        /// this lands on them.
        /// </summary>
        private float SnappedTime(float x)
        {
            HumanoidAction action = Stage.Source;
            float width = _lanes.resolvedStyle.width;
            return action != null && width > 0f
                ? ActionClip.OnFrame(Mathf.Clamp01(x / width) * action.Length, action.Length, ViewerActionStage.FrameSeconds)
                : float.NaN;
        }

        /// <summary>Holds the body at the moment under <paramref name="x"/> (the lanes' own pixels), snapped as <see cref="SnappedTime"/>.</summary>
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
