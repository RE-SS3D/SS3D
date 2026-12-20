#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Systems.Combat;
using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Both hands on a two-handed gun (<see cref="TwoHandedWeaponRules"/>). A gun that takes both hands is held with one until the
    /// owner puts the other hand on it: clicking the gun's well with the empty hand selected, the gun's menu, or X twice. The server
    /// keeps the gun in the selected hand (moving it there when the selected hand was the empty one), keeps the other hand empty and reserved, and drops the state the moment that stops being true
    /// (the gun leaves its hand, a hand is lost). It is state, not a one-shot, so a client that joins late sees the rifle stance.
    /// </summary>
    public partial class Hands
    {
        /// <summary>Both hands are meant to be on the wielded two-handed gun. Read it through <see cref="TwoHandedWeaponRules.TryGetGrippedItem"/>, which also checks the hands.</summary>
        private readonly SyncVar<bool> _twoHandGrip = new();

        /// <summary>The owner chose to hold a two-handed gun with both hands (the hands may not agree yet).</summary>
        public bool TwoHandGrip => _twoHandGrip.Value;

        /// <summary>
        /// Owner: the other hand goes on the gun in one hand, or comes off it. Does nothing, and says so, when there is neither
        /// a gun to put the hands on nor a grip to let go of.
        /// </summary>
        public bool RequestToggleTwoHandGrip()
        {
            bool grip = !TwoHandedWeaponRules.TryGetGrippedItem(this, out _, out _);
            if (!IsOwner || !enabled || (grip && !TwoHandedWeaponRules.TryFindGripCandidate(this, out _, out _, out _)))
            {
                return false;
            }

            CmdSetTwoHandGrip(grip);
            return true;
        }

        /// <summary>
        /// Owner: a click on a hand's well. With a hand empty and selected, clicking the gun in the other hand puts that hand on it;
        /// clicking the hand that rests on a gun lets go. True when the click was one of those (and selects nothing).
        /// </summary>
        public bool TryRequestGripFromHandClick(Hand clicked)
        {
            if (!IsOwner || !enabled || !OtherHandRules.TryReadWellClick(this, clicked, out bool grip))
            {
                return false;
            }

            CmdSetTwoHandGrip(grip);
            return true;
        }

        [ServerRpc]
        public void CmdSetTwoHandGrip(bool grip) => ServerSetTwoHandGrip(grip);

        /// <summary>
        /// Server: puts the other hand on the gun, which ends up in the selected hand (moved there when that was the empty one), or
        /// lets go of it (the gun stays in its hand). False when there was nothing to do or the hands cannot.
        /// </summary>
        [Server]
        public bool ServerSetTwoHandGrip(bool grip)
        {
            if (!grip)
            {
                bool held = _twoHandGrip.Value;
                _twoHandGrip.Value = false;
                return held;
            }

            if (!TwoHandedWeaponRules.TryFindGripCandidate(this, out Hand gunHand, out Hand gripHand, out _)
                || !TwoHandedWeaponRules.TryMoveGun(gunHand, gripHand))
            {
                return false;
            }

            _dualWield.Value = false;
            _twoHandGrip.Value = true;
            _selectedHand.Value = gripHand;
            return true;
        }

        /// <summary>Server: starts or stops listening to what comes and goes in <paramref name="hand"/>.</summary>
        private void WatchHand(Hand hand, bool watch)
        {
            if (hand == null || hand.Container == null)
            {
                return;
            }

            hand.Container.OnItemAttached -= HandleHandContentsChanged;
            hand.Container.OnItemDetached -= HandleHandContentsChanged;
            if (watch)
            {
                hand.Container.OnItemAttached += HandleHandContentsChanged;
                hand.Container.OnItemDetached += HandleHandContentsChanged;
            }
        }

        private void HandleHandContentsChanged(object sender, Item item) => ServerEndBrokenGrip();

        /// <summary>Server: the grip ends when the gun or a hand is no longer there for it. Never moves anything itself.</summary>
        private void ServerEndBrokenGrip()
        {
            if (_twoHandGrip.Value && !TwoHandedWeaponRules.TryGetGrippedItem(this, out _, out _))
            {
                _twoHandGrip.Value = false;
            }

            ServerEndBrokenDualWield();
        }

        /// <summary>On the server and every client: the HUD's reserved hand follows the grip.</summary>
        private void SyncTwoHandGrip(bool oldValue, bool newValue, bool asServer) => TwoHandedWeaponRules.NotifyReservationChanged();
    }
}
