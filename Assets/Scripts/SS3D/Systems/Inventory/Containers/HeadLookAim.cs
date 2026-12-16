using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inputs;
using SS3D.Systems.Entities.Humanoid.Body;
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
    /// look under it needs no extra step. A press that starts over a panel is the panel's, and one the wielded gun's aim hold
    /// holds is the aim's (<see cref="Hands.AimHoldsRightButton"/>). Harm intent, a fall or letting go ends it.
    /// <see cref="Hands"/> owns it, ticks it and tells the others (<c>Hands.CmdLook</c>).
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
        private CursorSpotSends _sends;
        /// <summary>The side the body turns to while the cursor is behind it (+1 right, -1 left, 0 none yet).</summary>
        private float _bodySide;
        private Vector3 _point;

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
            bool down = _key.enabled && _key.IsPressed() && CursorSpot.HasInputFocus;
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

            // The server refuses the same cases (BodyAttention.MayLook); asking here keeps the button quiet.
            if (!BodyAttention.MayLook(_hands) || !_hands.TryGetComponent(out HumanoidController controller)
                || !CursorSpot.TryRead(controller, HeadLookRules.MaxHeightAboveFeet, out Vector3 point))
            {
                Cancel();
                return;
            }

            _point = point;
            _looking = true;
            TurnBody(controller, point);
            if (_sends.TrySend(point, Time.time))
            {
                _hands.CmdLook(point);
            }
        }

        /// <summary>Lets go of the look: the head comes back, here at once and for the others when they hear.</summary>
        public void Cancel()
        {
            _looking = false;
            _bodySide = 0f;
            if (!_sends.HasSent)
            {
                return;
            }

            _sends.Reset();
            if (_hands.IsOwner)
            {
                _hands.CmdStopLooking();
            }
        }

        /// <summary>
        /// A cursor further round than the torso and head do (<see cref="HeadLookRules.BodyTurnBearing"/>) turns the whole
        /// body after it, easing round (<see cref="HumanoidController.FaceLook"/>), until the cursor is back inside the
        /// limit. Only a body standing still that nothing else turns or holds (<see cref="HeadLookRules.CanTurnBody"/>): a
        /// walking body faces where it goes, with the head and torso looking to the side of it, and one at work faces its
        /// work. The turn is the owner's; every client sees the body's own turn.
        /// </summary>
        private void TurnBody(HumanoidController controller, Vector3 point)
        {
            if (!HeadLookRules.CanTurnBody(controller.HasMovementInput, controller.IsFacingAim, IsBodyHeld(controller)))
            {
                _bodySide = 0f;
                controller.EndLookFacing();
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

            if (SeatRegistry.TryGetSeatOf(body.gameObject, out ISeat seat) && seat.Phase == SeatPhase.Seated)
            {
                // Seated, holding the look turns the seat round to face the cursor (owner, 2026-12-15): the step spins or
                // swivels to it. A seat that holds still (a booth) keeps the sitter facing the way it does.
                if (!seat.Rolls && !seat.Spins)
                {
                    return;
                }

                controller.FaceLook(Quaternion.LookRotation(flat, Vector3.up).eulerAngles.y, HeadLookRules.BodyTurnHoldSeconds);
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

        /// <summary>
        /// An interaction has the body: it keeps the body facing its target, or plays over the whole of it (a floor bend, the
        /// kneel, wall work).
        /// </summary>
        private bool IsBodyHeld(HumanoidController controller) => controller.IsFacingHeld
            || (_hands.TryGetComponent(out AnimationOrchestrator orchestrator) && orchestrator.IsFullBodyInteractionPlaying);
    }
}
