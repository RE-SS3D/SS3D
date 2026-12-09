using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>Where a body is aiming a drop (the drop key held), as the other clients are told.</summary>
    public struct DropAimState
    {
        public bool Active;
        public HandSide Side;
        public Vector3 Point;
    }

    /// <summary>
    /// The owner's drop key. A press shorter than <see cref="DropRules.HoldSeconds"/> drops to the side on release; held longer,
    /// the arm points toward the mouse and letting go drops that way. Escape, swapping hands, or anything that takes the item
    /// or the use of the hand away calls it off, and nothing is dropped. <see cref="Hands"/> owns it and ticks it.
    /// </summary>
    public sealed class DropAim
    {
        /// <summary>The other clients hear where it points at most this often, seconds, and only when it has moved.</summary>
        private const float SendSeconds = 0.1f;
        private const float SendMoved = 0.1f;

        private static DropAim Current;

        private readonly Hands _hands;
        private readonly InputAction _key;
        private Hand _hand;
        private Item _item;
        private float _pressedAt;
        private bool _aiming;
        private bool _hasPoint;
        private Vector3 _point;
        private Vector3 _sentPoint;
        private float _nextSend;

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
            _hasPoint = false;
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
            bool unfocused = !UnityEngine.Application.isFocused
                && InputSystem.settings.backgroundBehavior != InputSettings.BackgroundBehavior.IgnoreFocus;
            if (escape || unfocused || !_key.enabled || _hands.SelectedHand != _hand || _hand.ItemInHand != _item || !CanDrop(_hand))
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

            if (_hasPoint)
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

            if (!_hasPoint || (Time.time >= _nextSend && (point - _sentPoint).sqrMagnitude > SendMoved * SendMoved))
            {
                _hands.CmdAimDrop(_hand.Side, point);
                _sentPoint = point;
                _nextSend = Time.time + SendSeconds;
            }

            _hasPoint = true;
        }

        /// <summary>The key came up: toward the point if it was aiming, else out to the side.</summary>
        private void Release()
        {
            Hand hand = _hand;
            bool aimed = _aiming && _hasPoint;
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
            _hands.CmdDropToward(hand.Side, _point, item != null ? item.transform.position : hand.transform.position);
            if (_hands.TryGetComponent(out InteractionController interactions))
            {
                // The cross that marked the spot presses in, as it does for a click that puts the item down.
                interactions.HoverCursor.Confirm(CursorConfirm.Place);
            }
        }

        /// <summary>The server refuses the same cases; asking here keeps the key quiet.</summary>
        private bool CanDrop(Hand hand)
        {
            if (!_hands.IsOwner || !_hands.enabled || !hand.CanDropHeldItem())
            {
                return false;
            }

            // Drop is a Help-mode world verb; Harm is combat-exclusive (melee / future combat chords).
            IIntentProvider intent = _hands.GetComponentInParent<IIntentProvider>() ?? _hands.GetComponent<IIntentProvider>();
            return intent == null || intent.CurrentIntent == IntentType.Help;
        }

        /// <summary>The spot under the cursor.</summary>
        private bool TryGetPoint(out Vector3 point)
        {
            point = default;
            if (!_hands.TryGetComponent(out HumanoidController controller) || !controller.TryGetCombatAimRay(out Ray ray, out point))
            {
                return false;
            }

            // A wall's top or a lintel under the cursor says little about where to: read the cursor on the floor instead.
            float feet = _hands.transform.position.y;
            if (point.y > feet + DropRules.MaxHeightOffset
                && new Plane(Vector3.up, new Vector3(0f, feet, 0f)).Raycast(ray, out float distance))
            {
                point = ray.GetPoint(distance);
            }

            return true;
        }
    }
}
