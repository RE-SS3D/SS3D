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
    /// The menu entry of a gun, or any item held as one (<see cref="RangedItemExtension"/>), for holding it with both hands, or letting go with one: the same toggle as clicking the gun's well with
    /// the other hand empty, and X twice (<see cref="Hands.RequestToggleTwoHandGrip"/>). Offered while the gun is the selected hand's item,
    /// under any intent (it works while aiming), and never on a plain click.
    /// </summary>
    public sealed class TwoHandGripInteraction : IInteraction, IMenuOnlyInteraction, IAnyIntentInteraction
    {
        private readonly RangedItemExtension _weapon;

        public TwoHandGripInteraction(RangedItemExtension weapon)
        {
            _weapon = weapon;
        }

        public string GetName(InteractionEvent interactionEvent) =>
            IsGripped(ResolveHands(interactionEvent?.Source)) ? "Hold with one hand" : "Hold with both hands";

        public string GetGenericName() => "Two-hand grip";

        public Sprite GetIcon(InteractionEvent interactionEvent) => Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Take);

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            Hands hands = ResolveHands(interactionEvent?.Source);
            if (_weapon == null || hands == null)
            {
                return false;
            }

            return TwoHandedWeaponRules.TryGetGrippedItem(hands, out _, out RangedItemExtension gripped)
                ? gripped == _weapon
                : TwoHandedWeaponRules.TryFindGripCandidate(hands, out _, out _, out RangedItemExtension candidate) && candidate == _weapon;
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            Hands hands = ResolveHands(interactionEvent.Source);
            if (hands != null)
            {
                hands.ServerSetTwoHandGrip(!IsGripped(hands));
            }

            return false;
        }

        private static bool IsGripped(Hands hands) => TwoHandedWeaponRules.TryGetGrippedItem(hands, out _, out _);

        private static Hands ResolveHands(IInteractionSource source)
        {
            if (source == null)
            {
                return null;
            }

            Hand hand = source.GetRootSource() as Hand;
            if (hand == null)
            {
                hand = source.GetComponentInTree<Hand>();
            }

            // HandsController is only set on the server; the client finds the body's hands from the hand.
            return hand == null ? null : hand.HandsController != null ? hand.HandsController : hand.GetComponentInParent<Hands>();
        }
    }
}
