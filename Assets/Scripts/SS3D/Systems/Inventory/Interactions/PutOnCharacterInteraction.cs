using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Inventory.Interactions
{
    /// <summary>
    /// Delayed put of the active hand's item into an empty slot on another character, the take's mirror
    /// (inventory-storage.md §9; /tg/'s strip menu equips as well as unequips). Started from a click on an empty slot
    /// of the Search paperdoll while holding something; same windup, range and warning as a take.
    /// </summary>
    public sealed class PutOnCharacterInteraction : DelayedInteraction
    {
        private const float DefaultCheckIntervalSeconds = 0.25f;

        private readonly HumanInventory _victimInventory;
        private readonly CharacterExamineSlot _slot;
        private readonly Item _item;

        public PutOnCharacterInteraction(HumanInventory victimInventory, CharacterExamineSlot slot, Item item, float delaySeconds)
        {
            _victimInventory = victimInventory;
            _slot = slot;
            _item = item;
            Delay = delaySeconds;
            CheckInterval = DefaultCheckIntervalSeconds;
        }

        public float DelaySeconds => Delay;

        /// <inheritdoc />
        /// UITK slot spinner owns client feedback — no progress ring.
        public override IClientInteraction CreateClient(InteractionEvent interactionEvent) => null;

        public override string GetName(InteractionEvent interactionEvent) => "Put on";

        public override string GetGenericName() => "PutOnCharacter";

        /// <summary>The empty container on <paramref name="victim"/> that <paramref name="slot"/> puts <paramref name="item"/> into.</summary>
        public static bool TryGetTarget(HumanInventory victim, CharacterExamineSlot slot, Item item, out AttachedContainer target, out Vector2Int position)
        {
            target = null;
            position = default;
            if (victim == null || item == null || CharacterExamineContentBuilder.TryGetItemInSlot(victim, slot, out _))
            {
                return false;
            }

            if (slot is CharacterExamineSlot.HandLeft or CharacterExamineSlot.HandRight)
            {
                int index = slot == CharacterExamineSlot.HandLeft ? 0 : 1;
                Hands hands = victim.Hands;
                target = hands != null && index < hands.PlayerHands.Count ? hands.PlayerHands[index]?.Container : null;
                return target != null && target.TryFindPositionFor(item, out position);
            }

            if (!CharacterExamineSlotContainerMap.TryGetContainerTypes(slot, out ContainerType primary, out ContainerType secondary))
            {
                return false;
            }

            return Fits(victim, primary, CharacterExamineSlotContainerMap.ContainerIndex(slot), item, out target, out position)
                || (secondary != ContainerType.None && Fits(victim, secondary, 0, item, out target, out position));
        }

        public override bool CanInteract(InteractionEvent interactionEvent)
        {
            if (interactionEvent.Source is not Hand hand || hand.ItemInHand != _item || _item == null
                || !hand.Container.CanRemoveItem(_item) || SuitBoundItem.IsBound(_item))
            {
                return false;
            }

            HumanInventory takerInventory = hand.GetComponentInParent<HumanInventory>();
            if (!CharacterLootUtility.IsOtherCharacter(takerInventory, _victimInventory)
                || !TryGetTarget(_victimInventory, _slot, _item, out _, out _))
            {
                return false;
            }

            // Hand range against the victim root, as for a take.
            return hand.CanInteract(_victimInventory.gameObject) || InteractionExtensions.RangeCheck(interactionEvent);
        }

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (!CanInteract(interactionEvent) || interactionEvent.Source is not Hand hand
                || !TryGetTarget(_victimInventory, _slot, _item, out AttachedContainer target, out Vector2Int position))
            {
                return;
            }

            _item.GiveOwnership(target.Owner);
            hand.Container.TransferItemToOther(_item, position, target);
        }

        public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
        {
        }

        private static bool Fits(HumanInventory victim, ContainerType type, int index, Item item, out AttachedContainer target, out Vector2Int position)
        {
            position = default;
            return victim.TryGetTypeContainer(type, index, out target) && target.Empty && target.TryFindPositionFor(item, out position);
        }
    }
}
