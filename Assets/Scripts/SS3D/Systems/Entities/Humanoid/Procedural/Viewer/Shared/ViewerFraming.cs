using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The workbench's camera focus. The camera looks at a point the panel picks (the edited point, the item or the
    /// character, the item by default) and keeps it: an edit, an undo or a redo never moves the camera, and neither does the
    /// hold taking a new pose while time is stopped. The point is taken again when what it is about changes (another item,
    /// hand, tab, part or focus), and followed while time runs (a stance blending in, an aim sweeping) and for a few frames
    /// after a change, while the copies of the item take their poses. The FRAME button and F set the angle and the distance too.
    /// </summary>
    internal sealed class ViewerFraming
    {
        private const float CharacterFocusHeight = 1.15f;
        private const int FocusSettleFrames = 3;

        private readonly ViewerWorkbench _bench;
        private readonly ProceduralAnimationViewer _viewer;

        private ViewerFocus _focus = ViewerFocus.Item;
        private Vector3 _focusPoint;
        private bool _hasFocusPoint;
        private int _focusKey;
        private int _focusSettle;

        internal ViewerFraming(ViewerWorkbench bench)
        {
            _bench = bench;
            _viewer = bench.Viewer;
        }

        /// <summary>What the camera looks at.</summary>
        internal ViewerFocus Focus
        {
            get => _focus;
            set
            {
                if (_focus == value)
                {
                    return;
                }

                _focus = value;
                ViewerOrbitCamera orbit = _viewer.View.Orbit;
                if (orbit != null)
                {
                    // Only how far: the angle is where the tester put it.
                    orbit.Distance = FocusDistance();
                }

                Refocus();
            }
        }

        /// <summary>How far the camera stands from what it looks at, metres.</summary>
        private float FocusDistance() => _focus switch
        {
            ViewerFocus.Character => 3.4f,
            ViewerFocus.Point => 0.7f,
            _ => _bench.Current.HandsFramed == ViewerHands.Both ? 1.3f : 0.7f,
        };

        /// <summary>Puts the camera in front of what it looks at, at the distance and angle for the hands shown, and takes the focus again.</summary>
        internal void Frame()
        {
            ViewerOrbitCamera orbit = _viewer.View.Orbit;
            if (orbit == null || _viewer.Procedural == null)
            {
                return;
            }

            // The body faces its +Z, so a camera at yaw 180 from it looks at the front; the right hand is on the +X side.
            ViewerHands hands = _bench.Current.HandsFramed;
            bool whole = _focus == ViewerFocus.Character;
            orbit.Distance = FocusDistance();
            orbit.Yaw = _viewer.Procedural.transform.eulerAngles.y + (whole ? 180f : hands == ViewerHands.Right ? 210f : hands == ViewerHands.Left ? 150f : 180f);
            orbit.Pitch = whole ? 14f : 18f;
            Refocus();
        }

        /// <summary>The point the camera looks at, or false when there is none (not in this mode, or the body has no sockets).</summary>
        internal bool TryGetFocus(out Vector3 focus)
        {
            focus = default;
            if (!_bench.Active || _bench.SocketOf(false) == null || _bench.SocketOf(true) == null)
            {
                return false;
            }

            if (!_hasFocusPoint)
            {
                UpdateFocusPoint();
            }

            focus = _focusPoint;
            return _hasFocusPoint;
        }

        /// <summary>Takes the focus point again (and follows it a few frames while the hold takes its pose).</summary>
        internal void Refocus()
        {
            _focusKey = FocusKey();
            _focusSettle = FocusSettleFrames;
            UpdateFocusPoint();
        }

        /// <summary>A mode starts: the point the last one looked at is dropped.</summary>
        internal void Forget() => _hasFocusPoint = false;

        /// <summary>Every frame: the focus is taken again when what it is about changed, and follows while time runs.</summary>
        internal void Tick()
        {
            if (_bench.Current.Dragging)
            {
                // The point a drag moves is not chased by the camera: the drag would pull it along.
                return;
            }

            if (FocusKey() != _focusKey)
            {
                Refocus();
            }
            else if (_focusSettle > 0 || !_viewer.Clock.Paused)
            {
                _focusSettle = Mathf.Max(0, _focusSettle - 1);
                UpdateFocusPoint();
            }
        }

        /// <summary>After an undo or a redo: what the focus is about is what it was, so the camera stays where it is.</summary>
        internal void KeepFocus()
        {
            _focusKey = FocusKey();
            _focusSettle = 0;
        }

        private int FocusKey() => System.HashCode.Combine((int)_focus, _bench.Current.FocusKey(_focus));

        private void UpdateFocusPoint()
        {
            _hasFocusPoint = false;
            Transform body = _viewer.Procedural != null ? _viewer.Procedural.transform : null;
            if (!_bench.Active || body == null)
            {
                return;
            }

            Vector3 point;
            bool found;
            switch (_focus)
            {
                case ViewerFocus.Character:
                    point = body.position + (Vector3.up * CharacterFocusHeight);
                    found = true;
                    break;
                case ViewerFocus.Point:
                    found = _bench.Current.TryFocusPoint(out point) || _bench.Current.TryFocusItem(out point);
                    break;
                default:
                    found = _bench.Current.TryFocusItem(out point);
                    break;
            }

            if (!found)
            {
                // No item to look at yet (the copies are not built): between the hands.
                Transform right = _bench.SocketOf(false);
                Transform left = _bench.SocketOf(true);
                if (right == null || left == null)
                {
                    return;
                }

                ViewerHands hands = _bench.Current.HandsFramed;
                point = hands == ViewerHands.Right ? right.position : hands == ViewerHands.Left ? left.position : (right.position + left.position) * 0.5f;
            }

            _focusPoint = point;
            _hasFocusPoint = true;
        }
    }
}
