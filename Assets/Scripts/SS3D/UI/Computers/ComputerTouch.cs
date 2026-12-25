using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers
{
    /// <summary>
    /// Makes a screen a touch screen: a tap leaves a ring and works what is under it, a drag pulls the list under it and
    /// shows nothing. Nothing reacts to a pointer merely passing over.
    /// </summary>
    internal sealed class ComputerTouch
    {
        /// <summary>How long a tapped thing stays lit, and how long a new page waits so that it is seen.</summary>
        public const long TapMs = 260;

        private const long PressLightMs = 120;
        private const float DragPx = 8f;

        private readonly VisualElement _screen;
        private readonly VisualElement _ring;
        private readonly Action _tapping;
        private readonly IVisualElementScheduledItem _light;
        private int _pointer = -1;
        private Vector2 _from;
        private Vector2 _last;
        private long _lastAt;
        private bool _dragged;
        private bool _stoppedList;
        private bool _typing;
        private PullList _list;
        private ComputerTap _tap;

        /// <param name="screen">Where touches count.</param>
        /// <param name="tapping">Called just before a tap is carried out.</param>
        public ComputerTouch(VisualElement screen, Action tapping)
        {
            _screen = screen;
            _tapping = tapping;
            _ring = new VisualElement { pickingMode = PickingMode.Ignore };
            _ring.AddToClassList("pda-ring");
            _light = screen.schedule.Execute(() => _tap?.AddToClassList(ComputerTap.TouchedClass));
            _light.Pause();
            screen.RegisterCallback<PointerDownEvent>(Down, TrickleDown.TrickleDown);
            screen.RegisterCallback<PointerMoveEvent>(Move, TrickleDown.TrickleDown);
            screen.RegisterCallback<PointerUpEvent>(Up, TrickleDown.TrickleDown);
            screen.RegisterCallback<PointerCaptureOutEvent>(Lost);
        }

        /// <summary>A finger is on the screen.</summary>
        public bool IsPressed => _pointer >= 0;

        private void Down(PointerDownEvent evt)
        {
            if (evt.button != 0 || _pointer >= 0 || evt.target is not VisualElement under)
            {
                return;
            }

            _pointer = evt.pointerId;
            _from = _last = Local(evt.position);
            _lastAt = evt.timestamp;
            _dragged = false;
            _list = Holding<PullList>(under);
            _stoppedList = _list != null && _list.IsRunning;
            _tap = _stoppedList ? null : Holding<ComputerTap>(under);
            _list?.Grab();
            _typing = Holding<TextField>(under) != null;

            // A field puts its cursor where it was touched, so it gets the touch as well.
            if (!_typing)
            {
                (_screen.focusController?.focusedElement as VisualElement)?.Blur();
                _screen.CapturePointer(_pointer);
                evt.StopPropagation();
            }

            if (_tap != null)
            {
                _light.ExecuteLater(PressLightMs);
            }
        }

        private void Move(PointerMoveEvent evt)
        {
            if (evt.pointerId != _pointer)
            {
                return;
            }

            Vector2 now = Local(evt.position);
            if (!_dragged && (now - _from).magnitude < DragPx)
            {
                return;
            }

            _dragged = true;
            Unlight();
            if (_list != null)
            {
                float passed = Mathf.Max(1f, evt.timestamp - _lastAt);
                _list.Pull(_from.y - now.y, (_last.y - now.y) / passed);

                // A pull over a note selects none of it.
                evt.StopImmediatePropagation();
            }

            _last = now;
            _lastAt = evt.timestamp;
        }

        private void Up(PointerUpEvent evt)
        {
            if (evt.pointerId != _pointer)
            {
                return;
            }

            ComputerTap tap = _tap;
            bool tapped = !_dragged && !_stoppedList;
            bool still = !_dragged || evt.timestamp - _lastAt > 80;
            End(still);
            if (!_typing)
            {
                _screen.ReleasePointer(evt.pointerId);
                evt.StopPropagation();
            }

            if (!tapped)
            {
                return;
            }

            Ring(_from);
            if (tap != null && tap.enabledInHierarchy)
            {
                tap.AddToClassList(ComputerTap.TouchedClass);
                tap.schedule.Execute(() => tap.RemoveFromClassList(ComputerTap.TouchedClass)).StartingIn(TapMs);
                _tapping();
                tap.Tap();
            }
        }

        private void Lost(PointerCaptureOutEvent evt)
        {
            if (evt.pointerId == _pointer)
            {
                End(true);
            }
        }

        private void End(bool still)
        {
            _pointer = -1;
            Unlight();
            _list?.LetGo(still);
            _list = null;
            _tap = null;
        }

        private void Unlight()
        {
            _light.Pause();
            _tap?.RemoveFromClassList(ComputerTap.TouchedClass);
            _tap = _dragged ? null : _tap;
        }

        /// <summary>Grows and fades by its own transition (ComputerScreen.uss).</summary>
        private void Ring(Vector2 at)
        {
            _ring.RemoveFromClassList("pda-ring--out");
            _ring.style.left = at.x;
            _ring.style.top = at.y;
            _screen.Add(_ring);
            _ring.schedule.Execute(() => _ring.AddToClassList("pda-ring--out")).StartingIn(20);
        }

        private Vector2 Local(Vector2 position) => _screen.WorldToLocal(position);

        private TElement Holding<TElement>(VisualElement under)
            where TElement : VisualElement
        {
            for (VisualElement at = under; at != null && at != _screen; at = at.hierarchy.parent)
            {
                if (at is TElement found)
                {
                    return found;
                }
            }

            return null;
        }
    }
}
