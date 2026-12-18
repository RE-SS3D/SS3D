using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// What a scrub is to an undo history: <see cref="Begin"/> when it starts, <see cref="End"/> when it is let go, so everything
    /// between is one step, and <see cref="Cancel"/> on Esc. Made for the clip's edits (<see cref="Clip"/>) or a history that can
    /// hold its steps together (<see cref="Steps"/>).
    /// </summary>
    internal sealed class ViewerScrubEdit
    {
        private readonly Action _begin;
        private readonly Func<bool> _open;
        private readonly Action _end;
        private readonly Func<bool> _cancel;

        private ViewerScrubEdit(Action begin, Func<bool> open, Action end, Func<bool> cancel)
        {
            _begin = begin;
            _open = open;
            _end = end;
            _cancel = cancel;
        }

        /// <summary>False once something else closed the scrub's edit (Esc taken by the viewer's keys): the scrub stops.</summary>
        internal bool Open => _open();

        /// <summary>A scrub of a clip's number: one clip edit (<see cref="ViewerClipEdits.Begin"/>), Esc cancelling it.</summary>
        internal static ViewerScrubEdit Clip(ViewerClipEdits edits)
        {
            int token = 0;
            return new ViewerScrubEdit(
                () => token = edits.Begin("a scrub"),
                () => edits.Owns(token),
                () =>
                {
                    if (edits.Owns(token))
                    {
                        edits.End();
                    }
                },
                () =>
                {
                    if (edits.Owns(token))
                    {
                        edits.Cancel();
                    }

                    return true;
                });
        }

        /// <summary>
        /// A scrub on a history whose steps <paramref name="hold"/> keeps as one until <paramref name="release"/>. Esc calls
        /// <paramref name="cancel"/>, which puts back what the scrub changed and says so; when none (or it says false), Esc sets the number back.
        /// </summary>
        internal static ViewerScrubEdit Steps(Action hold, Action release, Func<bool> cancel = null) =>
            new(hold, () => true, release, cancel ?? (() => false));

        internal void Begin() => _begin();

        internal void End() => _end();

        /// <summary>Puts back what the scrub changed; false when the number must be set back instead.</summary>
        internal bool Cancel() => _cancel();
    }

    /// <summary>
    /// A number's label dragged sideways scrubs the number, as Unity's inspector does: once the pointer has gone
    /// <see cref="ViewerGizmo.DragPixels"/>, each pixel moves it one step of the precision it is shown at, Shift four steps, Alt a
    /// quarter. The scrub is one undo step (<see cref="ViewerScrubEdit"/>), and Esc puts the number back. A press with no drag
    /// changes nothing.
    /// </summary>
    internal sealed class ViewerScrub
    {
        private const float Fast = 4f;
        private const float Slow = 0.25f;

        private readonly VisualElement _handle;
        private readonly Func<float> _get;
        private readonly Action<float> _set;
        private readonly float _step;
        private readonly Func<ViewerScrubEdit> _edit;
        private readonly Action _starting;
        private int _pointer = -1;
        private float _pressX;
        private float _lastX;
        private float _start;
        private float _moved;
        private float _applied;
        private bool _scrubbing;
        private bool _cancelled;
        private ViewerScrubEdit _open;
        private IVisualElementScheduledItem _watch;

        /// <param name="handle">What is dragged: the number's letter, or its caption.</param>
        /// <param name="format">The number's format ("0.00"): a step is one unit of its last digit.</param>
        /// <param name="edit">The scrub's undo, asked for when a scrub starts; none: no undo step, Esc sets the number back.</param>
        /// <param name="starting">Called as a scrub starts (the box lets go of the keyboard).</param>
        internal ViewerScrub(VisualElement handle, Func<float> get, Action<float> set, string format, Func<ViewerScrubEdit> edit, Action starting)
        {
            _handle = handle;
            _get = get;
            _set = set;
            _step = StepOf(format);
            _edit = edit;
            _starting = starting;
            handle.pickingMode = PickingMode.Position;
            handle.AddToClassList("ih-scrub");
            handle.RegisterCallback<PointerDownEvent>(OnDown);
            handle.RegisterCallback<PointerMoveEvent>(OnMove);
            handle.RegisterCallback<PointerUpEvent>(OnUp);
            handle.RegisterCallback<PointerCaptureOutEvent>(_ => Finish());
        }

        internal bool Scrubbing => _scrubbing;

        /// <summary>One unit of <paramref name="format"/>'s last digit: 0.01 for "0.00", 1 for "0".</summary>
        internal static float StepOf(string format)
        {
            int point = string.IsNullOrEmpty(format) ? -1 : format.IndexOf('.');
            int digits = point < 0 ? 0 : format.Length - point - 1;
            return Mathf.Pow(10f, -digits);
        }

        /// <summary>The number <paramref name="pixels"/> of drag (each times its speed) from <paramref name="start"/>, rounded to a step.</summary>
        internal static float Scrubbed(float start, float pixels, float step) => Mathf.Round((start + (pixels * step)) / step) * step;

        private void OnDown(PointerDownEvent evt)
        {
            if (evt.button != 0 || _pointer >= 0)
            {
                return;
            }

            _pointer = evt.pointerId;
            _handle.CapturePointer(evt.pointerId);
            _pressX = evt.position.x;
            _lastX = _pressX;
            _start = _get();
            _moved = 0f;
            _applied = _start;
            _scrubbing = false;
            _cancelled = false;
            evt.StopPropagation();
        }

        private void OnMove(PointerMoveEvent evt)
        {
            if (evt.pointerId != _pointer || !_handle.HasPointerCapture(evt.pointerId))
            {
                return;
            }

            evt.StopPropagation();
            if (_cancelled)
            {
                return;
            }

            if (!_scrubbing)
            {
                if (Mathf.Abs(evt.position.x - _pressX) < ViewerGizmo.DragPixels)
                {
                    return;
                }

                Start(evt.position.x);
                return;
            }

            if (_open != null && !_open.Open)
            {
                // The viewer's Esc cancelled the edit: the number is back; the rest of the drag does nothing.
                _cancelled = true;
                return;
            }

            Keyboard keyboard = Keyboard.current;
            bool fast = evt.shiftKey || (keyboard != null && keyboard.shiftKey.isPressed);
            bool slow = evt.altKey || (keyboard != null && keyboard.altKey.isPressed);
            _moved += (evt.position.x - _lastX) * (fast ? Fast : slow ? Slow : 1f);
            _lastX = evt.position.x;
            float value = Scrubbed(_start, _moved, _step);
            if (!Mathf.Approximately(value, _applied))
            {
                _applied = value;
                _set(value);
            }
        }

        private void OnUp(PointerUpEvent evt)
        {
            if (evt.pointerId != _pointer)
            {
                return;
            }

            evt.StopPropagation();
            if (_handle.HasPointerCapture(evt.pointerId))
            {
                _handle.ReleasePointer(evt.pointerId);
            }

            Finish();
        }

        private void Start(float x)
        {
            _starting?.Invoke();
            _scrubbing = true;
            _lastX = x;
            _open = _edit?.Invoke();
            _open?.Begin();
            _handle.AddToClassList("is-scrubbing");
            _watch = _handle.schedule.Execute(WatchEscape).Every(0);
        }

        /// <summary>Esc while scrubbing puts the number back; the drag then does nothing until let go.</summary>
        private void WatchEscape()
        {
            Keyboard keyboard = Keyboard.current;
            if (!_scrubbing || _cancelled || keyboard == null || !keyboard.escapeKey.wasPressedThisFrame)
            {
                return;
            }

            _cancelled = true;
            if (_open == null || !_open.Cancel())
            {
                _set(_start);
            }

            _applied = _start;
        }

        /// <summary>The drag is over: a scrub is one undo step (none when it was cancelled or changed nothing).</summary>
        private void Finish()
        {
            if (_pointer < 0)
            {
                return;
            }

            _pointer = -1;
            _watch?.Pause();
            _watch = null;
            _handle.RemoveFromClassList("is-scrubbing");
            if (_scrubbing)
            {
                _open?.End();
            }

            _open = null;
            _scrubbing = false;
        }
    }
}
