using System;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Systems.Combat;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// The other hand, as one gesture (F twice, <c>HumanoidCombatController</c>): onto the gun in one hand (a two-hand grip,
    /// <see cref="TwoHandedWeaponRules"/>), or, with a gun in each hand, onto aiming both (<see cref="DualWieldRules"/>).
    /// </summary>
    public partial class Hands
    {
        /// <summary>What "use the other hand too" does now.</summary>
        public enum OtherHandAction
        {
            None,
            GripGun,
            LetGoOfGrip,
            DualWield,
            LetGoOfDualWield,
        }

        /// <summary>Both guns, one in each hand, are meant to be aimed together. Read it through <see cref="DualWieldRules.TryGet"/>, which also checks the hands.</summary>
        private readonly SyncVar<bool> _dualWield = new();

        /// <summary>The owner chose to aim two guns at once (the hands may not agree yet).</summary>
        public bool DualWield => _dualWield.Value;

        /// <summary>Raised on the server and on every client when <see cref="DualWield"/> changes.</summary>
        public event Action DualWieldChanged;

        /// <summary>What the other hand would do now: let go of what it is on, or take hold of the gun or the second gun. Pure of ownership.</summary>
        public OtherHandAction NextOtherHandAction()
        {
            if (TwoHandedWeaponRules.TryGetGrippedWeapon(this, out _, out _))
            {
                return OtherHandAction.LetGoOfGrip;
            }

            if (DualWieldRules.TryGet(this, out _, out _, out _, out _))
            {
                return OtherHandAction.LetGoOfDualWield;
            }

            if (TwoHandedWeaponRules.TryFindGripCandidate(this, out _, out _, out _))
            {
                return OtherHandAction.GripGun;
            }

            return DualWieldRules.TryFindCandidate(this) ? OtherHandAction.DualWield : OtherHandAction.None;
        }

        /// <summary>Owner: the other hand goes onto the gun (or the second gun), or comes off it. False when there is nothing for it to do.</summary>
        public bool RequestToggleOtherHand()
        {
            if (!IsOwner || !enabled)
            {
                return false;
            }

            OtherHandAction action = NextOtherHandAction();
            switch (action)
            {
                case OtherHandAction.GripGun:
                case OtherHandAction.LetGoOfGrip:
                    CmdSetTwoHandGrip(action == OtherHandAction.GripGun);
                    return true;
                case OtherHandAction.DualWield:
                case OtherHandAction.LetGoOfDualWield:
                    CmdSetDualWield(action == OtherHandAction.DualWield);
                    return true;
                default:
                    return false;
            }
        }

        [ServerRpc]
        public void CmdSetDualWield(bool dual) => ServerSetDualWield(dual);

        /// <summary>Server: aims both guns together, or stops. False when there was nothing to do or the hands cannot.</summary>
        [Server]
        public bool ServerSetDualWield(bool dual)
        {
            if (!dual)
            {
                bool held = _dualWield.Value;
                _dualWield.Value = false;
                return held;
            }

            if (!DualWieldRules.TryFindCandidate(this))
            {
                return false;
            }

            _dualWield.Value = true;
            return true;
        }

        /// <summary>Server: the dual wield ends when a hand no longer holds a gun. Never moves anything itself.</summary>
        private void ServerEndBrokenDualWield()
        {
            if (_dualWield.Value && !DualWieldRules.TryGet(this, out _, out _, out _, out _))
            {
                _dualWield.Value = false;
            }
        }

        private void SyncDualWield(bool oldValue, bool newValue, bool asServer) => DualWieldChanged?.Invoke();
    }
}
