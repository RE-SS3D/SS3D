using SS3D.Systems.Inventory.Containers;

namespace SS3D.Systems.Combat
{
    /// <summary>What "use the other hand too" does now (<see cref="OtherHandRules.Next"/>).</summary>
    public enum OtherHandAction
    {
        None,
        GripGun,
        LetGoOfGrip,
        DualWield,
        LetGoOfDualWield,
    }

    /// <summary>
    /// What the owner's other hand would do, read from what the hands hold: go onto the gun in one hand (a two-hand grip,
    /// <see cref="TwoHandedWeaponRules"/>), onto a second gun (<see cref="DualWieldRules"/>), or come off either. Pure of
    /// ownership; <see cref="Hands"/> asks it and sends the choice to the server.
    /// </summary>
    public static class OtherHandRules
    {
        /// <summary>What the other hand would do now (F twice): let go of what it is on, or take hold of the gun or the second gun.</summary>
        public static OtherHandAction Next(Hands hands)
        {
            if (TwoHandedWeaponRules.TryGetGrippedWeapon(hands, out _, out _))
            {
                return OtherHandAction.LetGoOfGrip;
            }

            if (DualWieldRules.TryGet(hands, out _, out _, out _, out _))
            {
                return OtherHandAction.LetGoOfDualWield;
            }

            if (TwoHandedWeaponRules.TryFindGripCandidate(hands, out _, out _, out _))
            {
                return OtherHandAction.GripGun;
            }

            return DualWieldRules.TryFindCandidate(hands) ? OtherHandAction.DualWield : OtherHandAction.None;
        }

        /// <summary>
        /// Whether a click on <paramref name="clicked"/>'s well is about the grip, and which way: with a hand empty and selected,
        /// clicking the gun in the other hand puts that hand on it (<paramref name="grip"/>); clicking the hand that rests on a
        /// gun lets go.
        /// </summary>
        public static bool TryReadWellClick(Hands hands, Hand clicked, out bool grip)
        {
            grip = false;
            if (clicked == null)
            {
                return false;
            }

            if (TwoHandedWeaponRules.IsHandReserved(clicked, hands))
            {
                return true;
            }

            Hand selected = hands.SelectedHand;
            grip = selected != null && selected != clicked && selected.IsEmpty()
                && TwoHandedWeaponRules.TryFindGripCandidate(hands, out Hand gunHand, out _, out _) && gunHand == clicked;
            return grip;
        }
    }
}
