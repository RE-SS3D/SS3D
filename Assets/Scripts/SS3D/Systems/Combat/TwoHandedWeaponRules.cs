using System;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// How a gun is held, any gun (rifles and pistols alike): in one hand, the other hand free for something else, or with both
    /// hands on it. Held with one hand a rifle is aimed from the hip and a pistol held out on the aim line. Both hands on it is the
    /// player's choice (<see cref="Hands.TwoHandGrip"/>, replicated by the server): the gun then sits in the hand that was selected
    /// (it stays there, or moves there from the other hand; the owner, 2026-12-14), the other hand rests on it and is reserved, and
    /// the body takes the stance of the gun's hold style (the rifle's, or the pistol's with the other hand cupping it), mirrored
    /// for a gun in the left hand. The state is only kept while it holds
    /// (<see cref="TryGetGrippedWeapon"/>), so a gun that leaves its hand, or an item in the reserved hand, never leaves a grip
    /// behind. <see cref="RangedWeaponProfile.RequiresBothHands"/> is not what decides this any more (it only marks a heavy gun).
    /// </summary>
    public static class TwoHandedWeaponRules
    {
        /// <summary>A held item started or stopped taking both hands (<see cref="IOccupiesBothHands"/>), or a gun's grip changed (<see cref="Hands.TwoHandGrip"/>), for the HUD.</summary>
        public static event Action ReservationChanged;

        public static void NotifyReservationChanged() => ReservationChanged?.Invoke();

        /// <summary>Whether <paramref name="item"/> is a gun, which either hand holds and both can be put on.</summary>
        public static bool CanTakeBothHands(Item item)
        {
            return item != null && item.TryGetComponent(out RangedWeaponItemExtension _);
        }

        /// <summary>
        /// Whether <paramref name="item"/> may enter <paramref name="targetHand"/>: only the hand the other hand's grip
        /// reserves refuses. A two-handed gun fits either hand.
        /// </summary>
        public static bool CanPlaceInHand(Item item, Hand targetHand, Hands hands, Hand vacated = null)
        {
            return item == null || targetHand == null || !IsHandReserved(targetHand, hands, vacated);
        }

        /// <summary>
        /// Picks the hand that should receive <paramref name="item"/>: <paramref name="preferredHand"/> when it is free (a
        /// two-handed gun included, in whichever hand it is picked up with).
        /// </summary>
        /// <remarks>
        /// <paramref name="vacated"/> counts as empty: a hand whose item is already on its way elsewhere.
        /// </remarks>
        public static bool TryResolveHandForItem(Hands hands, Item item, Hand preferredHand, out Hand targetHand,
            Hand vacated = null)
        {
            targetHand = null;
            if (item == null || hands == null)
            {
                return false;
            }

            if (preferredHand == null || !(preferredHand == vacated || preferredHand.IsEmpty())
                || !CanPlaceInHand(item, preferredHand, hands, vacated))
            {
                return false;
            }

            targetHand = preferredHand;
            return true;
        }

        /// <summary>
        /// When dropping onto a hand well, checks the hand it stands for can take <paramref name="item"/>, so the HUD highlight
        /// and the transfer agree with a pickup.
        /// </summary>
        public static bool TryResolveHandContainerForItem(
            Hands hands,
            Item item,
            AttachedContainer preferredContainer,
            out AttachedContainer targetContainer)
        {
            targetContainer = preferredContainer;
            if (hands == null || item == null || preferredContainer == null)
            {
                return preferredContainer != null;
            }

            Hand preferredHand = FindHandForContainer(hands, preferredContainer);
            if (!TryResolveHandForItem(hands, item, preferredHand, out Hand targetHand) || targetHand?.Container == null)
            {
                return false;
            }

            targetContainer = targetHand.Container;
            return true;
        }

        public static Hand FindHand(Hands hands, HandSide side)
        {
            if (hands?.PlayerHands == null)
            {
                return null;
            }

            foreach (Hand hand in hands.PlayerHands)
            {
                if (hand != null && hand.Side == side)
                {
                    return hand;
                }
            }

            return null;
        }

        public static Hand FindHandForContainer(Hands hands, AttachedContainer container)
        {
            if (hands?.PlayerHands == null || container == null)
            {
                return null;
            }

            foreach (Hand hand in hands.PlayerHands)
            {
                if (hand != null && hand.Container == container)
                {
                    return hand;
                }
            }

            return null;
        }

        /// <summary>
        /// True when the other hand is on a gun held with both hands, or holds an item that takes both hands now
        /// (<see cref="IOccupiesBothHands"/>): this hand rests on it, takes nothing and cannot be selected.
        /// </summary>
        public static bool IsHandReserved(Hand hand, Hands hands, Hand vacated = null)
        {
            Hand other = FindOtherHand(hands, hand);
            if (other == null || other == vacated)
            {
                return false;
            }

            Item otherItem = other.ItemInHand;
            if (otherItem != null && otherItem.TryGetComponent(out IOccupiesBothHands both) && both.OccupiesBothHands)
            {
                return true;
            }

            // The grip is only there while this hand is empty (TryGetGrippedWeapon): a flag left over with something in it reserves nothing.
            return hands.TwoHandGrip && CanTakeBothHands(otherItem) && (hand.Container == null || hand.IsEmpty());
        }

        /// <summary>
        /// The gun both hands are on: the grip was chosen (<see cref="Hands.TwoHandGrip"/>), the gun sits in one hand and the
        /// other hand is empty. <paramref name="gunHand"/> is the hand that holds it.
        /// </summary>
        public static bool TryGetGrippedWeapon(Hands hands, out Hand gunHand, out RangedWeaponItemExtension weapon)
        {
            gunHand = null;
            weapon = null;
            return hands != null && hands.TwoHandGrip && TryFindGunInGripHand(hands, out gunHand, out weapon);
        }

        /// <summary>
        /// A gun that both hands could be put on: in one hand, the other hand empty, no drag in it, both arms working
        /// and the body able to act. <paramref name="gripHand"/> is the hand it would sit in: the selected hand, so the gun stays
        /// where it is when its own hand is selected and moves to the selected empty hand otherwise (the owner, 2026-12-14: "needs
        /// to stay at the selected hand or swap to the selected hand"). False while the hands are already on it.
        /// </summary>
        public static bool TryFindGripCandidate(Hands hands, out Hand gunHand, out Hand gripHand, out RangedWeaponItemExtension weapon)
        {
            gunHand = null;
            gripHand = null;
            weapon = null;
            if (hands?.PlayerHands == null || TryGetGrippedWeapon(hands, out _, out _))
            {
                return false;
            }

            foreach (Hand hand in hands.PlayerHands)
            {
                Item item = hand != null && hand.Container != null ? hand.ItemInHand : null;
                if (item == null || !item.TryGetComponent(out RangedWeaponItemExtension candidate))
                {
                    continue;
                }

                Hand other = FindOtherHand(hands, hand);
                if (other == null || other.Container == null || !other.IsEmpty() || DragHands.IsDraggingHand(other)
                    || !hand.CanActNow() || !other.CanUseHand)
                {
                    continue;
                }

                gunHand = hand;
                gripHand = hands.SelectedHand == other ? other : hand;
                weapon = candidate;
                return true;
            }

            return false;
        }

        /// <summary>Server: puts the gun in <paramref name="from"/> into <paramref name="to"/>, the empty hand, when it is not there.</summary>
        public static bool TryMoveGun(Hand from, Hand to)
        {
            if (from == to)
            {
                return true;
            }

            Item gun = from != null ? from.ItemInHand : null;
            return gun != null && to != null && from.Container.TransferItemToOther(gun, Vector2Int.zero, to.Container);
        }

        /// <summary>
        /// Held firearm for fire/reload: the gun both hands are on, from its hand even when another hand is selected, else
        /// whatever gun the selected hand holds (a pistol, or a two-handed gun held with one hand).
        /// </summary>
        public static bool TryGetWieldedRangedWeapon(
            Hands hands,
            out Hand holdingHand,
            out RangedWeaponItemExtension weapon)
        {
            if (TryGetGrippedWeapon(hands, out holdingHand, out weapon))
            {
                return true;
            }

            holdingHand = null;
            weapon = null;
            Hand selected = hands != null ? hands.SelectedHand : null;
            Item selectedItem = selected != null ? selected.ItemInHand : null;
            if (selectedItem != null && selectedItem.TryGetComponent(out weapon))
            {
                holdingHand = selected;
                return true;
            }

            weapon = null;
            return false;
        }

        /// <summary>Item that drives combat stance / arm-hold while a gun is wielded.</summary>
        public static Item ResolvePresentationItem(Hands hands)
        {
            if (TryGetWieldedRangedWeapon(hands, out Hand holdingHand, out _))
            {
                return holdingHand.ItemInHand;
            }

            return hands?.SelectedHand?.ItemInHand;
        }

        /// <summary>A gun held with both hands is posed from its own hand; otherwise mirror follows the selected hand.</summary>
        public static bool ShouldMirrorUpperBody(Hands hands)
        {
            if (TryGetGrippedWeapon(hands, out Hand gunHand, out _))
            {
                return gunHand.Side == HandSide.Left;
            }

            Hand active = hands?.SelectedHand;
            return active != null && active.Side == HandSide.Left;
        }

        /// <summary>
        /// True when the wielded gun uses <see cref="WeaponHoldStyle.Pistol"/>. <paramref name="offHandBusy"/> is true when the
        /// pistol is aimed with one hand: both hands are not on it (<see cref="TryGetGrippedWeapon"/>, as for any gun) or the other
        /// hand holds an item, so that arm keeps its own hold pose instead of the grip.
        /// </summary>
        public static bool IsPistolHold(Hands hands, out bool offHandBusy)
        {
            offHandBusy = false;
            if (!TryGetWieldedRangedWeapon(hands, out Hand holdingHand, out RangedWeaponItemExtension weapon)
                || weapon.Profile.HoldStyle != WeaponHoldStyle.Pistol)
            {
                return false;
            }

            Hand offHand = FindOtherHand(hands, holdingHand);
            offHandBusy = !TryGetGrippedWeapon(hands, out _, out _) || (offHand != null && !offHand.IsEmpty());
            return true;
        }

        /// <summary>
        /// True when the wielded gun is aimed with one hand from the hip: a gun that is not held as a pistol (it holds itself out
        /// in one hand already) and does not have both hands on it, aimed this way until the player puts the other hand on it
        /// (<see cref="TryGetGrippedWeapon"/>). A pistol aimed with one hand keeps the pistol's hold, held out on the aim line
        /// (<see cref="IsPistolHold"/>'s <c>offHandBusy</c>). Between the two this is the one place that says when any gun is aimed
        /// one-handed; the body only follows it (<c>HumanoidBodyStateMachine.SetRangedHold</c>).
        /// </summary>
        public static bool IsAimedOneHanded(Hands hands)
        {
            return TryGetWieldedRangedWeapon(hands, out _, out RangedWeaponItemExtension weapon)
                && weapon.Profile.HoldStyle != WeaponHoldStyle.Pistol
                && !TryGetGrippedWeapon(hands, out _, out _);
        }

        /// <summary>A gun in one hand with the other hand empty: the structure of a grip, chosen or not.</summary>
        private static bool TryFindGunInGripHand(Hands hands, out Hand gunHand, out RangedWeaponItemExtension weapon)
        {
            gunHand = null;
            weapon = null;
            if (hands.PlayerHands == null)
            {
                return false;
            }

            foreach (Hand hand in hands.PlayerHands)
            {
                Item item = hand != null && hand.Container != null ? hand.ItemInHand : null;
                if (item == null || !item.TryGetComponent(out RangedWeaponItemExtension candidate))
                {
                    continue;
                }

                Hand other = FindOtherHand(hands, hand);
                if (other == null || other.Container == null || !other.IsEmpty())
                {
                    continue;
                }

                gunHand = hand;
                weapon = candidate;
                return true;
            }

            return false;
        }

        /// <summary>The hand that is not <paramref name="hand"/> (a body has two), or null.</summary>
        public static Hand FindOtherHand(Hands hands, Hand hand)
        {
            if (hands?.PlayerHands == null || hand == null)
            {
                return null;
            }

            foreach (Hand candidate in hands.PlayerHands)
            {
                if (candidate != null && candidate != hand)
                {
                    return candidate;
                }
            }

            return null;
        }
    }
}
