using SS3D.Core;
using SS3D.Systems.Audio;
using SS3D.UI.MachineInterface;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers
{
    /// <summary>
    /// Makes a screen a computer's: a click sounds and works what is under the cursor, a second one soon after opens an icon,
    /// and a list has a scrollbar to drag. Nothing reacts to the cursor merely passing over.
    /// </summary>
    internal sealed class ComputerMouse
    {
        private const float AgainSeconds = 0.5f;
        private const float ClickVolume = 0.16f;

        private readonly VisualElement _screen;
        private int _pointer = -1;
        private ComputerTap _tap;
        private ComputerTap _lastTap;
        private float _lastAt;
        private PullList _list;
        private float _from;

        /// <param name="screen">Where the mouse counts.</param>
        public ComputerMouse(VisualElement screen)
        {
            _screen = screen;
            screen.RegisterCallback<PointerDownEvent>(Down, TrickleDown.TrickleDown);
            screen.RegisterCallback<PointerMoveEvent>(Move, TrickleDown.TrickleDown);
            screen.RegisterCallback<PointerUpEvent>(Up, TrickleDown.TrickleDown);
            screen.RegisterCallback<PointerCaptureOutEvent>(_ => End());
            screen.RegisterCallback<PointerEnterEvent>(_ => ShowArrow(true));
            screen.RegisterCallback<PointerLeaveEvent>(_ => ShowArrow(false));
            screen.RegisterCallback<DetachFromPanelEvent>(_ => ShowArrow(false));
        }

        /// <summary>The button is down on the screen.</summary>
        public bool IsPressed => _pointer >= 0;

        private static void ShowArrow(bool on)
        {
            if (SubSystems.TryGet(out MachineInterfaceSubSystem windows))
            {
                windows.PointerIsOnMouseScreen = on;
            }
        }

        private void Down(PointerDownEvent evt)
        {
            if (evt.button != 0 || _pointer >= 0 || evt.target is not VisualElement under)
            {
                return;
            }

            if (SubSystems.TryGet(out PersonalAudioSubSystem audio))
            {
                audio.PlayCue(ConsoleAudio.Click, ClickVolume);
            }

            // A field gets the mouse itself: it puts its cursor where it was clicked and selects as it is dragged.
            if (Holding<TextField>(under) != null)
            {
                return;
            }

            _pointer = evt.pointerId;
            (_screen.focusController?.focusedElement as VisualElement)?.Blur();
            _screen.CapturePointer(_pointer);
            _list = Holding<PullList>(under);
            if (_list != null && _list.IsBar(under))
            {
                _from = evt.position.y;
                _list.GrabBar(evt.position);
                return;
            }

            _list = null;
            _tap = Holding<ComputerTap>(under);
            if (_tap == null || !_tap.enabledInHierarchy)
            {
                _tap = null;
                return;
            }

            bool again = _tap == _lastTap && Time.unscaledTime - _lastAt < AgainSeconds;
            _lastTap = again ? null : _tap;
            _lastAt = Time.unscaledTime;
            _tap.AddToClassList(ComputerTap.TouchedClass);
            _tap.MouseDown(again);
        }

        private void Move(PointerMoveEvent evt)
        {
            if (evt.pointerId != _pointer)
            {
                return;
            }

            _list?.DragBar(evt.position.y - _from);
            _tap?.EnableInClassList(ComputerTap.TouchedClass, _tap.worldBound.Contains(evt.position));
        }

        private void Up(PointerUpEvent evt)
        {
            if (evt.pointerId != _pointer)
            {
                return;
            }

            // Let go off it, a button does nothing.
            ComputerTap tap = _tap != null && _tap.worldBound.Contains(evt.position) ? _tap : null;
            End();
            _screen.ReleasePointer(evt.pointerId);
            tap?.Tap();
        }

        private void End()
        {
            _pointer = -1;
            _tap?.RemoveFromClassList(ComputerTap.TouchedClass);
            _tap = null;
            _list?.LetGo(true);
            _list = null;
        }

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
