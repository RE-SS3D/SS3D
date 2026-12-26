#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Shuttles;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>Where a body is aiming a drop (the drop key held), as the other clients are told.</summary>
    public struct DropAimState
    {
        public bool Active;
        public HandSide Side;
        public GridPoint Point;
    }

    /// <summary>
    /// The owner's drop key. A press shorter than <see cref="DropRules.HoldSeconds"/> drops to the side on release; held longer,
    /// the arm points toward the mouse and letting go drops that way. Escape, swapping hands, or anything that takes the item
    /// or the use of the hand away calls it off, and nothing is dropped. <see cref="Hands"/> owns it and ticks it.
    /// </summary>
    public sealed class DropAim
    {
        private static DropAim Current;

        private readonly Hands _hands;
        private readonly InputAction _key;
        private Hand _hand;
        private Item _item;
        private float _pressedAt;
        private bool _aiming;
        private Vector3 _point;
        /// <summary>When the other clients hear where it points; once they have, letting go drops toward the point.</summary>
        private CursorSpotSends _sends;

        public DropAim(Hands hands, InputAction key)
        {
            _hands = hands;
            _key = key;
        }

        /// <summary>
        /// A drop is under way on this client, so Escape is its to take (it calls the drop off, and must not open the menu as
        /// well).
        /// </summary>
        public static bool ClaimsEscape => Current?._hand != null && Current._hands != null;

        /// <summary>The key has been held long enough that the arm points at the cursor (a tap is not aiming).</summary>
        public bool IsAiming => _hand != null && _aiming;

        /// <summary>The drop key went down.</summary>
        public void Press()
        {
            Hand hand = _hands.SelectedHand;
            if (hand == null || !CanDrop(hand))
            {
                return;
            }

            Current = this;
            _hand = hand;
            _item = hand.ItemInHand;
            _pressedAt = Time.time;
            _aiming = false;
            _sends.Reset();
        }

        /// <summary>Every frame while the key is held: aims, lets go, or gives up.</summary>
        public void Tick()
        {
            if (_hand == null)
            {
                return;
            }

            // A disabled action (typing, a menu) and a lost focus both read as a released key: neither is a drop.
            bool escape = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
            if (escape || !CursorSpot.HasInputFocus || !_key.enabled || _hands.SelectedHand != _hand || _hand.ItemInHand != _item || !CanDrop(_hand))
            {
                Cancel();
                return;
            }

            if (!_key.IsPressed())
            {
                Release();
                return;
            }

            _aiming |= Time.time - _pressedAt >= DropRules.HoldSeconds;
            if (_aiming && TryGetPoint(out Vector3 point))
            {
                _point = point;
                Show(point);
            }
        }

        /// <summary>Calls the drop off: the arm comes back and the item stays in hand.</summary>
        public void Cancel()
        {
            if (_hand == null)
            {
                return;
            }

            if (_sends.HasSent)
            {
                if (_hands.TryGetComponent(out HumanoidDropPoint pose))
                {
                    pose.StopAiming();
                }

                if (_hands.IsOwner)
                {
                    _hands.CmdStopDropAim();
                }
            }

            _hand = null;
        }

        private void Show(Vector3 point)
        {
            if (_hands.TryGetComponent(out HumanoidDropPoint pose))
            {
                pose.Aim(_hand.Side, point);
            }

            if (_sends.TrySend(point, Time.time))
            {
                _hands.CmdAimDrop(_hand.Side, GridPoint.At(point));
            }
        }

        /// <summary>The key came up: toward the point if it was aiming, else out to the side.</summary>
        private void Release()
        {
            Hand hand = _hand;
            bool aimed = _aiming && _sends.HasSent;
            _hand = null;
            _hands.TryGetComponent(out HumanoidHandRelease release);
            if (!aimed)
            {
                // The hotkey lets go where the hand is: no reach to the floor, the hand opens and goes back to its idle, at
                // once here and when the item leaves the hand elsewhere.
                if (release != null)
                {
                    release.PlayPredicted(hand.Side);
                }

                hand.CmdDropHeldItem();
                return;
            }

            // The drop's own sway, toward the spot, from the raised arm.
            if (release != null)
            {
                release.PlayPredicted(hand.Side, _point - _hands.transform.position);
            }

            if (_hands.TryGetComponent(out HumanoidDropPoint pose))
            {
                pose.LetGo(hand.Side, _point);
            }

            Item item = hand.ItemInHand;
            _hands.CmdDropToward(hand.Side, GridPoint.At(_point), GridPoint.At(item != null ? item.transform.position : hand.transform.position));
            if (_hands.TryGetComponent(out InteractionController interactions))
            {
                // The cross that marked the spot presses in, as it does for a click that puts the item down.
                interactions.HoverCursor.Confirm(CursorConfirm.Place);
            }
        }

        /// <summary>The server refuses the same cases; asking here keeps the key quiet. The key drops in any intent.</summary>
        private bool CanDrop(Hand hand)
        {
            return _hands.IsOwner && _hands.enabled && hand.CanDropHeldItem();
        }

        /// <summary>The spot under the cursor, read on the floor where it is higher than a drop reaches (a wall's top).</summary>
        private bool TryGetPoint(out Vector3 point)
        {
            point = default;
            return _hands.TryGetComponent(out HumanoidController controller)
                && CursorSpot.TryRead(controller, DropRules.MaxHeightOffset, out point);
        }
    }
}
