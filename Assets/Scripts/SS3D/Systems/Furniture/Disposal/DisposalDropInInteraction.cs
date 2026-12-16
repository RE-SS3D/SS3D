using FishNet.Object;
using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// Puts the held item into a disposal unit (design disposal.md §2), the same Tier 3 combine grammar used elsewhere for
    /// item-on-object actions. Offered with anything in hand: the unit says why when it won't take it.
    /// </summary>
    public sealed class DisposalDropInInteraction : IInteraction, IPlaceInteraction, IInteractionTierProvider, ITargetedInteraction
    {
        private readonly DisposalUnit _unit;

        public DisposalDropInInteraction(DisposalUnit unit)
        {
            _unit = unit;
        }

        public string GetName(InteractionEvent interactionEvent) => "Dispose";

        public string GetGenericName() => "Dispose";

        public Sprite GetIcon(InteractionEvent interactionEvent) =>
            Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Dispose);

        /// <summary>
        /// Above <see cref="SS3D.Systems.Inventory.Interactions.DropInteraction"/> (5) so primary-click
        /// on a unit while holding an item prefers Dispose over Drop.
        /// </summary>
        public int Priority => 40;

        public InteractionTier GetTier(InteractionEvent interactionEvent) => InteractionTier.Combine;

        public bool CanTarget(InteractionEvent originEvent, InteractionEvent targetEvent)
        {
            InteractionEvent combined = targetEvent.WithSource(originEvent.Source);
            return CanInteract(combined);
        }

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _unit != null && InteractionExtensions.RangeCheck(interactionEvent) && HeldItem(interactionEvent) != null;

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            Item item = HeldItem(interactionEvent);
            if (item != null && _unit != null)
            {
                _unit.ServerTryInsert(item, DisposalActor.Of(interactionEvent));
            }

            return false;
        }

        private static Item HeldItem(InteractionEvent interactionEvent)
        {
            if (interactionEvent.Source is not IGameObjectProvider provider || provider.GameObject == null)
            {
                return null;
            }

            Hands hands = provider.GameObject.GetComponentInParent<Hands>();
            return hands != null && !hands.SelectedHand.IsEmpty() ? hands.SelectedHand.ItemInHand : null;
        }
    }
}
