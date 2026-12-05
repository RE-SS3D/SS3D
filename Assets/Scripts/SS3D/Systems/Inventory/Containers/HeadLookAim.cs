using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inputs;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>Where a body is looking with its head (the look button held), as the other clients are told.</summary>
    public struct HeadLookState
    {
        public bool Active;
        public Vector3 Point;
    }

    /// <summary>
    /// The owner's look (the owner, 2026-12-05: "make your head follow the mouse, if the user holds RMB, on help. this should
    /// make you point your flashlight the mouse is too"). The right button held for <see cref="HeadLookRules.HoldSeconds"/> in
    /// Help intent turns the head toward the spot under the cursor for as long as it stays down, and a lit flashlight in hand
    /// shines there too. A shorter press is still the interaction menu's click: the menu opens on the press as ever, and a
    /// look under it needs no extra step. A press that starts over a panel is the panel's. Harm intent (a wielded gun's aim
    /// takes it), a fall or letting go ends it. <see cref="Hands"/> owns it, ticks it and tells the others
    /// (<c>Hands.CmdLook</c>).
    /// <para>
    /// Reads the <c>View Interactions</c> action, which is the right button and which the input contexts switch off while a
    /// menu or typing has the keyboard and mouse.
    /// </para>
    /// </summary>
    public sealed class HeadLookAim
    {
        private readonly Hands _hands;
        private readonly InputAction _key;
        private bool _pressed;
        private float _pressedAt;
        private bool _looking;
        private bool _sent;
        /// <summary>The side the body turns to while the cursor is behind it (+1 right, -1 left, 0 none yet).</summary>
        private float _bodySide;
        private Vector3 _point;
        private Vector3 _sentPoint;
        private float _nextSend;

        public HeadLookAim(Hands hands, InputAction key)
        {
            _hands = hands;
            _key = key;
        }

        /// <summary>This body is looking at the cursor now.</summary>
        public bool IsLooking => _looking;

        /// <summary>The spot it looks at, world space; meaningful while <see cref="IsLooking"/>.</summary>
        public Vector3 Point => _point;

        /// <summary>Every frame: watches the button, follows the cursor, and lets go when it should.</summary>
        public void Tick()
        {
            if (!_hands.IsOwner || !_hands.enabled)
            {
                _pressed = false;
                Cancel();
                return;
            }

            // A disabled action (typing, a menu) and a lost focus both read as a released button.
            bool down = _key.enabled && _key.IsPressed() && IsFocused();
            if (!down)
            {
                _pressed = false;
                Cancel();
                return;
            }

            if (!_pressed)
            {
                // Only a press that starts in the world counts; a held button that was down before is not a new one.
                if (!_key.WasPressedThisFrame() || InputInterface.IsPointerOverInterface())
                {
                    return;
                }

                _pressed = true;
                _pressedAt = Time.unscaledTime;
            }

            if (!HeadLookRules.IsHold(Time.unscaledTime - _pressedAt))
            {
                return;
            }

            if (!CanLook() || !_hands.TryGetComponent(out HumanoidController controller) || !TryGetPoint(controller, out Vector3 point))
            {
                Cancel();
                return;
            }

            _point = point;
            _looking = true;
            TurnBody(controller, point);
            if (HeadLookRules.ShouldSend(_sent, Time.time, _nextSend, point, _sentPoint))
            {
                _hands.CmdLook(point);
                _sent = true;
                _sentPoint = point;
                _nextSend = Time.time + HeadLookRules.SendSeconds;
            }
        }

        /// <summary>Lets go of the look: the head comes back, here at once and for the others when they hear.</summary>
        public void Cancel()
        {
            _looking = false;
            _bodySide = 0f;
            if (!_sent)
            {
                return;
            }

            _sent = false;
            if (_hands.IsOwner)
            {
                _hands.CmdStopLooking();
            }
        }

        /// <summary>The server refuses the same cases; asking here keeps the button quiet.</summary>
        private bool CanLook()
        {
            IIntentProvider intent = _hands.GetComponentInParent<IIntentProvider>();
            if (intent == null)
            {
                intent = _hands.GetComponent<IIntentProvider>();
            }

            bool help = intent == null || intent.CurrentIntent == IntentType.Help;
            bool onFeet = !_hands.TryGetComponent(out Ragdoll ragdoll) || (!ragdoll.IsKnockedDown && !ragdoll.IsDowned);
            return HeadLookRules.CanLook(help, onFeet);
        }

        /// <summary>
        /// A cursor further round than the torso and head do (<see cref="HeadLookRules.BodyTurnBearing"/>) turns the whole
        /// body after it, easing round (<see cref="HumanoidController.FaceLook"/>), until the cursor is back inside the
        /// limit. Only a body standing still and not facing its aim already turns: a walking body faces where it goes, with
        /// the head and torso looking to the side of it. The turn is the owner's; every client sees the body's own turn.
        /// </summary>
        private void TurnBody(HumanoidController controller, Vector3 point)
        {
            if (!HeadLookRules.CanTurnBody(controller.HasMovementInput, controller.IsFacingAim))
            {
                _bodySide = 0f;
                return;
            }

            Transform body = _hands.transform;
            Vector3 flat = point - body.position;
            flat.y = 0f;
            Vector3 forward = Vector3.ProjectOnPlane(body.forward, Vector3.up);
            if (flat.sqrMagnitude < HeadLookRules.MinBodyTurnDistance * HeadLookRules.MinBodyTurnDistance || forward.sqrMagnitude < 1e-6f)
            {
                return;
            }

            // The side kept while the cursor is behind, so crossing straight back turns the body on, not back the way it came.
            float bearing = HeadLookRules.KeepSideBehind(Vector3.SignedAngle(forward, flat, Vector3.up), ref _bodySide);
            float turn = HeadLookRules.BodyTurn(bearing, HeadLookRules.BodyTurnBearing);
            if (turn != 0f)
            {
                controller.FaceLook(body.eulerAngles.y + turn, HeadLookRules.BodyTurnHoldSeconds);
            }
        }

        /// <summary>The spot under the cursor: what the camera ray hits first, or the floor where that is a wall top.</summary>
        private bool TryGetPoint(HumanoidController controller, out Vector3 point)
        {
            point = default;
            if (!controller.TryGetCombatAimRay(out Ray ray, out Vector3 hit))
            {
                return false;
            }

            point = HeadLookRules.ReadPoint(ray, hit, _hands.transform.position.y);
            return true;
        }

        private static bool IsFocused() =>
            UnityEngine.Application.isFocused || InputSystem.settings.backgroundBehavior == InputSettings.BackgroundBehavior.IgnoreFocus;
    }
}
