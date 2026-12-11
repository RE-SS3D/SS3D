using System;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Humanoid;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Looking (<see cref="HeadLookAim"/> on the owner): the owner holds the right button and the head follows the cursor, and a
    /// lit flashlight in hand shines there. The owner tells the server where it looks and the server replicates it, so every
    /// client draws the head and the light from <see cref="TryGetLookPoint"/>. It is state, not a one-shot, because it lasts
    /// as long as the button is down: a client that joins late sees a body already looking.
    /// </summary>
    public partial class Hands
    {
        /// <summary>The owner's look button.</summary>
        private HeadLookAim _headLook;

        /// <summary>Where this body looks with its head (the look button held), for the other clients.</summary>
        private readonly SyncVar<HeadLookState> _headLookState = new();

        /// <summary>Server: the earliest time this body's next look is taken.</summary>
        private float _nextLookAllowed;

        /// <summary>
        /// Whether the right button's press is a wielded gun's aim hold, pending or aiming (<c>AimHold.HoldsButton</c>). The
        /// aim's owner (<c>OwnerIntent</c>, in Interactions) sets it; the look asks it when it decides, so neither depends on
        /// which of the two ticks first. Null on a body nothing aims for.
        /// </summary>
        public Func<bool> AimHoldsRightButton { get; set; }

        /// <summary>
        /// Whether this body looks at a spot now, and which: on its owner the cursor's own, at once; elsewhere the spot the owner
        /// sent. The head and a held flashlight follow it.
        /// </summary>
        public bool TryGetLookPoint(out Vector3 point)
        {
            if (IsOwner && _headLook != null)
            {
                point = _headLook.Point;
                return _headLook.IsLooking;
            }

            HeadLookState state = _headLookState.Value;
            point = state.Point;
            return state.Active;
        }

        /// <summary>The owner looks at <paramref name="point"/>: the others see its head turn.</summary>
        [AuthorityCheck(AuthorityKind.ServerDerived, "the caller's own body; the point only turns its head for others, in Help intent on its feet, and is rate limited")]
        [ServerRpc]
        public void CmdLook(Vector3 point)
        {
            if (Time.time < _nextLookAllowed || !RpcInput.IsInStation(point))
            {
                return;
            }

            if (!MayLook())
            {
                _headLookState.Value = default;
                return;
            }

            _nextLookAllowed = Time.time + HeadLookRules.MinRepeatSeconds;
            _headLookState.Value = new HeadLookState { Active = true, Point = point };
        }

        /// <summary>The owner let go of the look button.</summary>
        [ServerRpc]
        public void CmdStopLooking() => _headLookState.Value = default;

        /// <summary>
        /// Help intent, on its feet and the right button not the gun's aim hold: the owner's button asks before it looks and the
        /// server before it takes a look. Only the owner's own body knows of an aim hold (a host's too); a remote owner sends
        /// no look during one.
        /// </summary>
        internal bool MayLook()
        {
            IIntentProvider intent = GetComponentInParent<IIntentProvider>();
            if (intent == null)
            {
                intent = GetComponent<IIntentProvider>();
            }

            bool help = intent == null || intent.CurrentIntent == IntentType.Help;
            bool onFeet = !TryGetComponent(out Ragdoll ragdoll) || (!ragdoll.IsKnockedDown && !ragdoll.IsDowned);
            bool aimHold = AimHoldsRightButton != null && AimHoldsRightButton();
            return HeadLookRules.CanLook(help, onFeet, aimHold);
        }
    }
}
