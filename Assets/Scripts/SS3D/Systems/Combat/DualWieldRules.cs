using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// Two guns, one in each hand, aimed together: the owner's choice (<see cref="Hands.DualWield"/>, replicated by the server), made
    /// the way the other hand goes on a gun held with one (F twice, <see cref="TwoHandedWeaponRules"/>): "use the other hand too".
    /// The selected hand's gun is the one the body is held by (its muzzle aims the torso, it is the one fired first); the other
    /// hand's gun is aimed at the same point and fired right after it. Like the grip, the state only holds while both hands hold a gun
    /// (<see cref="TryGet"/>), so a gun that leaves a hand never leaves a dual wield behind. A flamethrower is never one of the two:
    /// it sprays from its own continuous fire, not a shot per press (<see cref="GunIn"/>).
    /// </summary>
    public static class DualWieldRules
    {
        /// <summary>Both hands hold a gun (the selected hand's is <paramref name="wielded"/>, the other's <paramref name="offGun"/>), chosen or not.</summary>
        public static bool TryFindGuns(Hands hands, out Hand wieldedHand, out RangedWeaponItemExtension wielded, out Hand offHand,
            out RangedWeaponItemExtension offGun)
        {
            wielded = null;
            offGun = null;
            offHand = null;
            wieldedHand = hands != null ? hands.SelectedHand : null;
            if (wieldedHand == null)
            {
                return false;
            }

            offHand = TwoHandedWeaponRules.FindOtherHand(hands, wieldedHand);
            return GunIn(wieldedHand, out wielded) && GunIn(offHand, out offGun);
        }

        /// <summary>
        /// The dual wield the owner chose: <see cref="Hands.DualWield"/> is set and both hands still hold a gun. A gun that is
        /// gripped with both hands is never one of two (the grip needs the other hand empty).
        /// </summary>
        public static bool TryGet(Hands hands, out Hand wieldedHand, out RangedWeaponItemExtension wielded, out Hand offHand,
            out RangedWeaponItemExtension offGun)
        {
            wieldedHand = null;
            wielded = null;
            offHand = null;
            offGun = null;
            return hands != null && hands.DualWield && TryFindGuns(hands, out wieldedHand, out wielded, out offHand, out offGun);
        }

        /// <summary>
        /// Two guns that could be aimed together: one in each hand, both arms working and the body able to act. False while they
        /// already are.
        /// </summary>
        public static bool TryFindCandidate(Hands hands)
        {
            return hands != null && !hands.DualWield
                && TryFindGuns(hands, out Hand wieldedHand, out _, out Hand offHand, out _)
                && wieldedHand.CanActNow() && offHand.CanActNow();
        }

        /// <summary>A gun that can be one of two: any but a flamethrower, so the candidate, the shot and the poses all leave it out.</summary>
        private static bool GunIn(Hand hand, out RangedWeaponItemExtension gun)
        {
            gun = null;
            Item item = hand != null && hand.Container != null ? hand.ItemInHand : null;
            return item != null && item.TryGetComponent(out gun) && gun.Profile.VisualStyle != RangedVisualStyle.Flame;
        }
    }
}
