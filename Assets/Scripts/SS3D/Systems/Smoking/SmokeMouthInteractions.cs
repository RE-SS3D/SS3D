using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Interactions;
using UnityEngine;

namespace SS3D.Systems.Smoking
{
    /// <summary>
    /// Puts a smoke between your lips: the mask slot, as /tg/ wears one (smoking.md §2). The one in your hand, or with an empty
    /// hand one lying about or in a pocket or bag of yours.
    /// </summary>
    public sealed class SmokeToMouthInteraction : IInteraction
    {
        private readonly Smokable _smoke;
        private readonly bool _isHeld;

        /// <param name="isHeld">The acting hand holds it.</param>
        public SmokeToMouthInteraction(Smokable smoke, bool isHeld)
        {
            _smoke = smoke;
            _isHeld = isHeld;
        }

        /// <summary>Held, below the puff, so the use key does this with an unlit smoke only. Else just below picking it up.</summary>
        public int Priority => _isHeld ? 50 : PickupInteraction.PickupPriority - 1;

        public InteractionClip Clip => _smoke.Item.Container == null ? InteractionClip.PickUp : InteractionClip.SmokeToMouth;

        public string GetName(InteractionEvent interactionEvent) => "Put in mouth";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Smoke);

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            Hand hand = HeldItems.GetActingHand(interactionEvent);
            AttachedContainer mouth = SmokerBody.MouthOf(hand);
            return mouth != null && _smoke.Item.Container != mouth
                && (hand.ItemInHand == null || hand.ItemInHand == _smoke.Item)
                && mouth.TryFindPositionFor(_smoke.Item, out _)
                && SmokerBody.CanGetAt(interactionEvent, _smoke, _smoke.Item);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            Hand hand = HeldItems.GetActingHand(interactionEvent);
            AttachedContainer mouth = SmokerBody.MouthOf(hand);
            if (mouth == null || !mouth.TryFindPositionFor(_smoke.Item, out Vector2Int position))
            {
                return false;
            }

            // As picking it up does: it becomes the wearer's.
            _smoke.Item.GiveOwnership(hand.Owner);
            if (_smoke.Item.Container != null)
            {
                _smoke.Item.Container.TransferItemToOther(_smoke.Item, position, mouth);
            }
            else
            {
                mouth.AddItemPosition(_smoke.Item, position);
            }

            return false;
        }
    }

    /// <summary>Takes the smoke from between your lips into the empty hand.</summary>
    public sealed class SmokeFromMouthInteraction : IInteraction
    {
        private readonly Smokable _smoke;

        public SmokeFromMouthInteraction(Smokable smoke) => _smoke = smoke;

        public int Priority => 50;

        public InteractionClip Clip => InteractionClip.SmokeFromMouth;

        public string GetName(InteractionEvent interactionEvent) => "Take out";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            interactionEvent.Source is Hand hand && hand.ItemInHand == null && SmokerBody.IsInOwnMouth(hand, _smoke);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (interactionEvent.Source is Hand hand && _smoke.Item.Container != null)
            {
                _smoke.Item.Container.TransferItemToOther(_smoke.Item, Vector2Int.zero, hand.Container);
            }

            return false;
        }
    }

    /// <summary>Drops your lit smoke and treads on it (/tg/ <c>put_out</c>): only a butt is left.</summary>
    public sealed class PutOutSmokeInteraction : IInteraction, INarratedInteraction, IMenuOnlyInteraction
    {
        private readonly Smokable _smoke;

        public PutOutSmokeInteraction(Smokable smoke) => _smoke = smoke;

        /// <summary>Below everything else a smoke offers: it can't be undone, so only the menu does it.</summary>
        public int Priority => 5;

        public string GetName(InteractionEvent interactionEvent) => "Put out";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Discard;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _smoke != null && _smoke.IsLit
            && (HeldItems.IsItemInActorHands(interactionEvent.Source, _smoke.Item) || SmokerBody.IsInOwnMouth(interactionEvent.Source, _smoke));

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _smoke.ServerPutOut();
            return false;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            // The smoke is gone by now, so the line doesn't name it.
            narration = new InteractionNarration(SmokingLines.PutOut, (byte)ActionVisibility.Public,
                InteractionNarration.ActorOf(interactionEvent), null, null);
            return true;
        }
    }
}
