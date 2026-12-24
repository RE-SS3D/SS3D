#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using FishNet.Object;
using SS3D.Core;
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
    /// hands, a swing, a throw, a gun aimed, a reach, a drop's aim, a drag or a knockdown ends it, and so does
    /// <see cref="PointRules.HoldSeconds"/>. When the arm can't rise (<see cref="PointRules.CanRaiseArm"/>), the click still
    /// tells the others what it pointed at, with the arm left down. <see cref="Hands"/> owns it and ticks it.
    /// <para>
    /// The button is read from the device (<see cref="HeldKey"/>), not from the <c>Point</c> action's own state, which only says
    /// whether the Gameplay context is live. Point can be rebound; on a key, travel does not matter. The camera's Mouse Rotation is a middle press plus a sideways move, and with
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

        /// <summary>
        /// Owner: whether the field of view shows a spot (fov.md §6); null before anything can tell. Set by the action message
        /// system, so Inventory doesn't depend on Vision, which depends on it.
        /// </summary>
        public static Func<Vector3, bool> IsInSight { get; set; }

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
            bool canPoint = hand != null && hand.Side == _side && CanPoint(hand)
                && _hands.TryGetComponent(out HumanoidPointGesture gesture) && CanRaiseArm(hand, gesture);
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
                if (HeldKey.WentDown(_key) && _key.enabled && CursorSpot.HasInputFocus && !InputInterface.IsPointerOverInterface())
                {
                    _pressed = true;
                    _pressedAt = cursor;
                    _travel = 0f;
                }

                return;
            }

            _travel = Mathf.Max(_travel, (cursor - _pressedAt).magnitude);
            // A menu or typing took the key, or the window lost focus: neither is a click.
            if (!_key.enabled || !CursorSpot.HasInputFocus)
            {
                _pressed = false;
                return;
            }

            if (HeldKey.IsDown(_key))
            {
                return;
            }

            _pressed = false;
            if (!HeldKey.IsOnMouse(_key) || PointRules.IsClick(_travel))
            {
                Start();
            }
        }

        private void Start()
        {
            // The server's own checks (PointRules.ServerAccepts), asked here so the owner never shows a line it refuses.
            Hand hand = _hands.SelectedHand;
            if (Time.time - _clickedAt < PointRules.OwnerRepeatSeconds
                || !CanPoint(hand)
                || !TryGetPoint(out Ray ray, out Vector3 point)
                || !_hands.TryGetComponent(out HumanoidPointGesture gesture))
            {
                return;
            }

            NetworkObject target = PointedAt(ray, ref point);
            if (!RpcInput.IsInStation(point))
            {
                return;
            }

            _clickedAt = Time.time;
            bool raiseArm = CanRaiseArm(hand, gesture);
            if (raiseArm)
            {
                _pointing = true;
                _side = hand.Side;
                _startedAt = Time.time;
                // Here at once; the others are told, and draw it when it reaches them.
                gesture.Aim(hand.Side, point);
            }

            _hands.CmdPoint(hand.Side, point, target, raiseArm);
            ShowOwnBubble(target);
        }

        /// <summary>
        /// What the click landed on: the highlighted object, when the point is on its own colliders (the aim point comes from
        /// the highlight, else from a physics ray that may have hit something behind it), in sight, and within
        /// <see cref="PointRules.MaxNameMetres"/> of the eye. An item in someone's hand, or anywhere else it shows while
        /// stored, has its colliders off, so the aim point went through it to what is behind: <paramref name="point"/> moves
        /// onto what it shows. This body stands for any other part of itself. The highlight still picks what the field of view
        /// blacks out, so naming that would tell the owner what is there. Null for a bare spot, one unseen or too far to name,
        /// or an object with no network identity, which the line then calls "over there".
        /// </summary>
        private NetworkObject PointedAt(Ray ray, ref Vector3 point)
        {
            if (!SubSystems.TryGet(out SelectionSubSystem selection)
                || !selection.TryGetCurrentSelectable(out Selectable highlighted)
                || highlighted == null)
            {
                return null;
            }

            bool stored = highlighted.TryGetComponent(out Item item) && OpenStorage.IsStoredInPlainView(item);
            if (!stored && highlighted.transform.IsChildOf(_hands.transform))
            {
                return _hands.NetworkObject;
            }

            bool onObject = stored
                ? SelectionTargetUtility.TryResolveInteractionPoint(ray, highlighted, out Vector3 hit, out _)
                : SelectionTargetUtility.TryRaycastSelectable(ray, highlighted, out hit, out _)
                    && (hit - point).sqrMagnitude <= OnObjectSqrMetres;
            if (!onObject || !PointRules.IsInNameRange(BodyAttention.PointEye(_hands), hit) || (IsInSight != null && !IsInSight(hit)))
            {
                return null;
            }

            point = hit;
            return highlighted.GetComponentInParent<NetworkObject>();
        }

        /// <summary>
        /// The owner's own copy of the line the others get: the server does not send a body its own (action-messages.md), and
        /// the owner's screen already shows what was pointed at.
        /// </summary>
        private void ShowOwnBubble(NetworkObject target) => OwnerPointed?.Invoke(_hands.NetworkObject, target);

        /// <summary>The server refuses the same cases (<see cref="BodyAttention.MayPointWith"/>); asking here keeps the click quiet.</summary>
        private bool CanPoint(Hand hand) => _hands.IsOwner && _hands.enabled && BodyAttention.MayPointWith(_hands, hand);

        /// <summary>
        /// Whether the arm rises for this point (<see cref="BodyAttention.MayRaiseArm"/>). Only the owner knows whether a reach, a
        /// swing, a throw, a drop's aim or a drag's hold has the arm (<see cref="HumanoidPointGesture.IsBlocked"/>).
        /// </summary>
        private bool CanRaiseArm(Hand hand, HumanoidPointGesture gesture) => BodyAttention.MayRaiseArm(_hands, hand, !gesture.IsBlocked);

        /// <summary>The spot under the cursor: the highlighted object's own point, or whatever the camera ray hits first.</summary>
        private bool TryGetPoint(out Ray ray, out Vector3 point)
        {
            ray = default;
            point = default;
            return _hands.TryGetComponent(out HumanoidController controller) && controller.TryGetCombatAimRay(out ray, out point);
        }
    }
}
