using System;
using FishNet.Object;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inputs;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Selection;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// The owner's point (the owner, 2026-12-05: "MMB on anything makes the finger of the selected hand point to it. Can be
    /// cancelled when moving"). A middle click that does not travel points the selected hand at the spot under the cursor
    /// (<see cref="HumanoidPointGesture"/>, which every client draws; <see cref="Hands"/> tells the others). Moving, swapping
    /// hands, leaving Help intent, a reach, a drop's aim, a drag or a knockdown ends it, and so does
    /// <see cref="PointRules.HoldSeconds"/>. <see cref="Hands"/> owns it and ticks it.
    /// <para>
    /// The middle button is read from the mouse, not from the <c>Point</c> action, which only says whether the Gameplay
    /// context is live. The camera's Mouse Rotation is a middle press plus a sideways move, and with
    /// <c>ShortcutKeysConsumeInputs</c> on, it takes the press from a plain middle-button action the moment the mouse
    /// moves (a jittery click would never reach this).
    /// </para>
    /// </summary>
    public sealed class PointAim
    {
        /// <summary>
        /// Owner: the local player pointed, at the target or at a bare spot (null). The action message system shows the owner
        /// their own line; an event, so Inventory doesn't depend on it.
        /// </summary>
        public static event Action<NetworkObject, NetworkObject> OwnerPointed;

        /// <summary>How far the click's spot may be from the highlighted object's own hit point and still be on it (squared, metres).</summary>
        private const float OnObjectSqrMetres = 0.05f * 0.05f;

        private readonly Hands _hands;
        private readonly InputAction _key;
        private bool _pressed;
        private Vector2 _pressedAt;
        private float _travel;
        private bool _pointing;
        private HandSide _side;
        private float _startedAt;
        private float _clickedAt = float.NegativeInfinity;

        public PointAim(Hands hands, InputAction key)
        {
            _hands = hands;
            _key = key;
        }

        /// <summary>This body is pointing now.</summary>
        public bool IsPointing => _pointing;

        /// <summary>Seconds since the last point click (infinity before the first): the cursor's confirmation runs on it.</summary>
        public float SecondsSinceClick => Time.time - _clickedAt;

        /// <summary>Every frame: watches for a middle click, and ends a point that should not go on.</summary>
        public void Tick()
        {
            if (!_hands.IsOwner)
            {
                return;
            }

            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                PollClick(mouse);
            }

            if (!_pointing)
            {
                return;
            }

            Hand hand = _hands.SelectedHand;
            bool moving = _hands.TryGetComponent(out HumanoidController controller) && controller.HasMovementInput;
            bool canPoint = hand != null && hand.Side == _side && CanPoint(hand);
            if (PointRules.ShouldStop(Time.time - _startedAt, moving, canPoint))
            {
                Cancel();
            }
        }

        /// <summary>Calls the point off: the arm comes down.</summary>
        public void Cancel()
        {
            if (!_pointing)
            {
                return;
            }

            _pointing = false;
            if (_hands.TryGetComponent(out HumanoidPointGesture gesture))
            {
                gesture.Stop();
            }

            _hands.CmdStopPointing();
        }

        private void PollClick(Mouse mouse)
        {
            Vector2 cursor = mouse.position.ReadValue();
            if (!_pressed)
            {
                if (mouse.middleButton.wasPressedThisFrame && _key.enabled && IsFocused() && !InputInterface.IsPointerOverInterface())
                {
                    _pressed = true;
                    _pressedAt = cursor;
                    _travel = 0f;
                }

                return;
            }

            _travel = Mathf.Max(_travel, (cursor - _pressedAt).magnitude);
            // A menu or typing took the key, or the window lost focus: neither is a click.
            if (!_key.enabled || !IsFocused())
            {
                _pressed = false;
                return;
            }

            if (mouse.middleButton.isPressed)
            {
                return;
            }

            _pressed = false;
            if (PointRules.IsClick(_travel))
            {
                Start();
            }
        }

        private void Start()
        {
            Hand hand = _hands.SelectedHand;
            if (!CanPoint(hand) || !TryGetPoint(out Ray ray, out Vector3 point) || !_hands.TryGetComponent(out HumanoidPointGesture gesture))
            {
                return;
            }

            _pointing = true;
            _side = hand.Side;
            _startedAt = Time.time;
            _clickedAt = Time.time;
            NetworkObject target = PointedAt(ray, point);
            // Here at once; the others are told, and draw it when it reaches them.
            gesture.Aim(hand.Side, point);
            _hands.CmdPoint(hand.Side, point, target);
            ShowOwnBubble(target);
        }

        /// <summary>
        /// What the click landed on: the highlighted object, when the point is on its own colliders (the aim point comes from
        /// the highlight, else from a physics ray that may have hit something behind it), and not this body. Null for a bare
        /// spot or an object with no network identity, which the line then calls "over there".
        /// </summary>
        private NetworkObject PointedAt(Ray ray, Vector3 point)
        {
            if (!SubSystems.TryGet(out SelectionSubSystem selection)
                || !selection.TryGetCurrentSelectable(out Selectable highlighted)
                || highlighted == null
                || highlighted.transform.IsChildOf(_hands.transform)
                || !SelectionTargetUtility.TryRaycastSelectable(ray, highlighted, out Vector3 hit, out _)
                || (hit - point).sqrMagnitude > OnObjectSqrMetres)
            {
                return null;
            }

            return highlighted.GetComponentInParent<NetworkObject>();
        }

        /// <summary>
        /// The owner's own copy of the line the others get: the server does not send a body its own (action-messages.md), and
        /// the owner's screen already shows what was pointed at.
        /// </summary>
        private void ShowOwnBubble(NetworkObject target) => OwnerPointed?.Invoke(_hands.NetworkObject, target);

        /// <summary>The server refuses the same cases; asking here keeps the click quiet.</summary>
        private bool CanPoint(Hand hand)
        {
            if (!_hands.IsOwner || !_hands.enabled)
            {
                return false;
            }

            // Pointing is a Help-mode gesture; Harm is combat's (the arms are in their stance).
            IIntentProvider intent = _hands.GetComponentInParent<IIntentProvider>();
            if (intent == null)
            {
                intent = _hands.GetComponent<IIntentProvider>();
            }

            bool help = intent == null || intent.CurrentIntent == IntentType.Help;
            bool available = hand != null
                && _hands.TryGetComponent(out HumanoidPointGesture gesture)
                && !gesture.IsBlocked
                && !DragHands.IsDraggingHand(hand);
            Item held = hand != null ? hand.ItemInHand : null;
            bool twoHanded = held != null && TwoHandedWeaponRules.RequiresBothHands(held, out _);
            return PointRules.CanPoint(hand != null, help, available, twoHanded);
        }

        /// <summary>The spot under the cursor: the highlighted object's own point, or whatever the camera ray hits first.</summary>
        private bool TryGetPoint(out Ray ray, out Vector3 point)
        {
            ray = default;
            point = default;
            return _hands.TryGetComponent(out HumanoidController controller) && controller.TryGetCombatAimRay(out ray, out point);
        }

        private static bool IsFocused() =>
            UnityEngine.Application.isFocused || InputSystem.settings.backgroundBehavior == InputSettings.BackgroundBehavior.IgnoreFocus;
    }
}
