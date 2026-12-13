using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Combat.Interactions
{
    /// <summary>
    /// The gun's menu entry for its fire selector (<see cref="RangedWeaponProfile.HasAutoFire"/>): "Switch to auto" fires while the
    /// trigger is held, "Switch to semi" fires once per click. Offered while the gun is in the holder's hand, under any intent (it
    /// works while aiming), and never on a plain click. The mode stays with the gun (<see cref="RangedWeaponRoundsReadout"/>).
    /// </summary>
    public sealed class FireModeInteraction : IInteraction, IMenuOnlyInteraction, IAnyIntentInteraction
    {
        private readonly RangedWeaponItemExtension _weapon;

        public FireModeInteraction(RangedWeaponItemExtension weapon)
        {
            _weapon = weapon;
        }

        public string GetName(InteractionEvent interactionEvent) =>
            _weapon != null && _weapon.IsAutomatic ? "Switch to semi" : "Switch to auto";

        public string GetGenericName() => "Fire mode";

        public Sprite GetIcon(InteractionEvent interactionEvent) =>
            Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Configure);

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            if (_weapon == null || !_weapon.Profile.HasAutoFire)
            {
                return false;
            }

            Hand hand = ResolveHand(interactionEvent?.Source);
            if (hand == null)
            {
                return false;
            }

            if (hand.ItemInHand != null && hand.ItemInHand.TryGetComponent(out RangedWeaponItemExtension held) && held == _weapon)
            {
                return true;
            }

            // Held with both hands, the gun sits in its own hand while the other rests on it.
            Hands hands = hand.HandsController != null ? hand.HandsController : hand.GetComponentInParent<Hands>();
            return TwoHandedWeaponRules.TryGetWieldedRangedWeapon(hands, out _, out RangedWeaponItemExtension wielded) && wielded == _weapon;
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _weapon.ServerSetAutomatic(!_weapon.IsAutomatic);
            return false;
        }

        private static Hand ResolveHand(IInteractionSource source)
        {
            if (source == null)
            {
                return null;
            }

            if (source.GetRootSource() is Hand rootHand)
            {
                return rootHand;
            }

            return source.GetComponentInTree<Hand>();
        }
    }
}
