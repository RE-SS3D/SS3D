using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>What the Item holds mode's camera looks at.</summary>
    public enum ViewerHoldFocus
    {
        /// <summary>The point being edited: where the gizmo sits.</summary>
        Point,
        /// <summary>The item in the hand (the middle of it, or of both copies when both hands hold it).</summary>
        Item,
        /// <summary>The whole character: the camera pulls back to the body.</summary>
        Character,
    }

    /// <summary>
    /// The Item holds mode's camera focus. The camera looks at a point the panel picks (the edited point, the item or the
    /// character, the item by default) and keeps it: an edit, an undo or a redo never moves the camera, and neither does the
    /// hold taking a new pose while time is stopped. The point is taken again when what it is about changes (another item,
    /// hand, tab, part or focus), and followed while time runs (a stance blending in, an aim sweeping) and for a few frames
    /// after a change, while the copies of the item take their poses. The FRAME button and F set the angle and the distance too.
    /// </summary>
    public sealed partial class ViewerHoldSetup
    {
        private const float CharacterFocusHeight = 1.15f;
        private const int FocusSettleFrames = 3;

        private ViewerHoldFocus _focus = ViewerHoldFocus.Item;
        private Vector3 _focusPoint;
        private bool _hasFocusPoint;
        private int _focusKey;
        private int _focusSettle;

        /// <summary>What the camera looks at.</summary>
        public ViewerHoldFocus Focus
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
            ViewerHoldFocus.Character => 3.4f,
            ViewerHoldFocus.Point => 0.7f,
            _ => _handsShown == ViewerHands.Both ? 1.3f : 0.7f,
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
            bool whole = _focus == ViewerHoldFocus.Character;
            orbit.Distance = FocusDistance();
            orbit.Yaw = _viewer.Procedural.transform.eulerAngles.y + (whole ? 180f : _handsShown == ViewerHands.Right ? 210f : _handsShown == ViewerHands.Left ? 150f : 180f);
            orbit.Pitch = whole ? 14f : 18f;
            Refocus();
        }

        /// <summary>The point the camera looks at, or false when there is none (not in this mode, or the body has no sockets).</summary>
        internal bool TryGetFocus(out Vector3 focus)
        {
            focus = default;
            if (!_active || SocketOf(false) == null || SocketOf(true) == null)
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

        /// <summary>Every frame: the focus is taken again when what it is about changed, and follows while time runs.</summary>
        private void TickFocus()
        {
            if (_gizmo.Dragging)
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

        /// <summary>What the focus is about: the same key is the same point, whatever an edit does to the pose.</summary>
        private int FocusKey()
        {
            return System.HashCode.Combine(_edit != null ? _edit.Prefab : null, (int)_focus, (int)_tab, _editLeft, _part, (int)_handsShown,
                (int)Context, Context == ViewerHoldContext.Combat ? (int)CombatTarget : -1);
        }

        /// <summary>After an undo or a redo: what the focus is about is what it was, so the camera stays where it is.</summary>
        private void KeepFocus()
        {
            _focusKey = FocusKey();
            _focusSettle = 0;
        }

        private void UpdateFocusPoint()
        {
            _hasFocusPoint = false;
            Transform body = _viewer.Procedural != null ? _viewer.Procedural.transform : null;
            if (!_active || body == null)
            {
                return;
            }

            Vector3 point;
            bool found = false;
            switch (_focus)
            {
                case ViewerHoldFocus.Character:
                    point = body.position + (Vector3.up * CharacterFocusHeight);
                    found = true;
                    break;
                case ViewerHoldFocus.Point:
                    found = TryFocusPoint(out point) || TryFocusItem(out point);
                    break;
                default:
                    found = TryFocusItem(out point);
                    break;
            }

            if (!found)
            {
                // No item to look at yet (the copies are not built): between the hands.
                Transform right = SocketOf(false);
                Transform left = SocketOf(true);
                if (right == null || left == null)
                {
                    return;
                }

                point = _handsShown == ViewerHands.Right ? right.position : _handsShown == ViewerHands.Left ? left.position : (right.position + left.position) * 0.5f;
            }

            _focusPoint = point;
            _hasFocusPoint = true;
        }

        /// <summary>Where the gizmo sits (the edited hand's grip point, a bone, the weapon), or the edited hand when there is no gizmo.</summary>
        private bool TryFocusPoint(out Vector3 point)
        {
            point = default;
            if (_edit == null)
            {
                return false;
            }

            bool built = Context == ViewerHoldContext.Combat && _tab == ViewerHoldTab.Grip ? TryBuildCombatFrame() : TryBuildFrame(out _);
            if (built)
            {
                point = _frame.Anchor;
                return true;
            }

            HandSlot hand = EditedSlot;
            if (hand.Socket == null || !ShowsHand(hand.Left))
            {
                return false;
            }

            point = hand.Socket.position;
            return true;
        }

        /// <summary>The middle of the item in each hand shown (the item a combat stance holds is the viewer's own).</summary>
        private bool TryFocusItem(out Vector3 centre)
        {
            Vector3 sum = Vector3.zero;
            int count = 0;
            foreach (HandSlot hand in _hands)
            {
                Transform root = ShowsHand(hand.Left) ? ItemRootOf(hand) : null;
                if (root == null)
                {
                    continue;
                }

                sum += ViewerItemPositioning.ItemCentre(root);
                count++;
            }

            centre = count > 0 ? sum / count : default;
            return count > 0;
        }

        /// <summary>The item a hand holds on screen: the hand's copy while carrying, else the one the combat stance holds (in the weapon hand).</summary>
        private Transform ItemRootOf(HandSlot hand)
        {
            return Carrying ? hand.ItemRoot : hand.Left == WeaponLeft ? _viewer.ItemPositioning.HeldItemRoot : null;
        }
    }
}
