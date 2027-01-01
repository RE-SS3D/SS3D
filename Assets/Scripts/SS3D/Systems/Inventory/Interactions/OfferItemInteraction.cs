using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Combat;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Inventory.Interactions
{
    /// <summary>
    /// Help, on someone else: holds what is in the hand out to them (inventory-storage.md §9). The last thing a click with an
    /// item does to a person, so a bandage or a syringe is still used on them. Done again, the hand comes back.
    /// </summary>
    public sealed class OfferItemInteraction : IInteraction, IIntentRestrictedInteraction, INarratedInteraction
    {
        private const byte Public = 0;

        /// <summary>Server: whom the last start offered the item to; null when it took the offer back.</summary>
        private Hands _offeredTo;

        public int Priority => -2;

        public IntentType AllowedIntent => IntentType.Help;

        public string GetName(InteractionEvent interactionEvent) => IsOffered(interactionEvent) ? "Stop offering" : "Offer";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            Hand hand = HeldItems.GetActingHand(interactionEvent);
            return hand != null && !hand.IsEmpty() && TryGetOther(interactionEvent, out Hands other) && HasUsableHand(other)
                && InteractionExtensions.RangeCheck(interactionEvent);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _offeredTo = null;
            Hand hand = HeldItems.GetActingHand(interactionEvent);
            // Asked here and not in CanInteract: with no offer to make, the next quick click would reload a gun instead.
            if (hand == null || !TryGetOther(interactionEvent, out Hands other) || MeleeRecoveryTracker.On(hand).IsBusy)
            {
                return false;
            }

            Recover(hand);
            if (hand.IsOfferedTo(other.NetworkObject))
            {
                hand.ServerEndOffer();
                return false;
            }

            hand.ServerOffer(other);
            _offeredTo = other;
            return false;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            Item item = HeldItems.GetHeldItem(interactionEvent);
            narration = _offeredTo == null || item == null
                ? default
                : new InteractionNarration(OfferLines.Offers, Public,
                    InteractionNarration.ActorOf(interactionEvent), _offeredTo.NetworkObject, item.NetworkObject);
            return !string.IsNullOrEmpty(narration.Key);
        }

        /// <summary>The hand's own recovery, as a hug's, so quick clicks don't offer and take back over and over in everyone's feed.</summary>
        private static void Recover(Hand hand)
        {
            MeleeRecoveryTracker.On(hand).BeginSwingCycle(0f, OfferRules.RecoverySeconds);
            CombatInteractionNetwork combat = hand.GetComponentInParent<CombatInteractionNetwork>();
            if (combat != null)
            {
                combat.ServerNotifyMeleeRecovery(hand, OfferRules.RecoverySeconds);
            }
        }

        /// <summary>The hands of the body clicked, when it is somebody else's.</summary>
        internal static bool TryGetOther(InteractionEvent interactionEvent, out Hands other)
        {
            other = interactionEvent.Target is IGameObjectProvider provider && provider.GameObject != null
                ? provider.GameObject.GetComponentInParent<Hands>()
                : null;
            return other != null && other != interactionEvent.Source.GetActorComponent<Hands>();
        }

        /// <summary>Someone out cold, or with both arms gone or cuffed, takes nothing.</summary>
        internal static bool HasUsableHand(Hands hands)
        {
            foreach (Hand hand in hands.PlayerHands)
            {
                if (hand != null && hand.CanUseHand)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsOffered(InteractionEvent interactionEvent)
        {
            Hand hand = HeldItems.GetActingHand(interactionEvent);
            return hand != null && TryGetOther(interactionEvent, out Hands other) && hand.IsOfferedTo(other.NetworkObject);
        }
    }

    /// <summary>
    /// Help, with an empty hand, on someone holding something out to you: takes it. Before anything else an empty hand does to
    /// them: someone crawling can offer too, and is helped up by the next click.
    /// </summary>
    public sealed class TakeOfferedInteraction : IInteraction, IIntentRestrictedInteraction, INarratedInteraction, IHeldOutInteraction
    {
        private const byte Public = 0;

        private readonly Hand _offering;
        private Item _taken;
        private Hands _giver;

        public TakeOfferedInteraction(Hand offering)
        {
            _offering = offering;
        }

        public int Priority => 50;

        public IntentType AllowedIntent => IntentType.Help;

        public InteractionClip Clip => InteractionClip.PickUp;

        /// <summary>The item, wherever on them the click was.</summary>
        public Vector3? HoldOutPoint
        {
            get
            {
                Item item = _offering != null ? _offering.ItemInHand : null;
                return item != null ? item.transform.position : null;
            }
        }

        public string GetName(InteractionEvent interactionEvent) => "Take offered item";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            Hand hand = HeldItems.GetActingHand(interactionEvent);
            Hands taker = interactionEvent.Source.GetActorComponent<Hands>();
            return hand != null && taker != null && hand.IsEmpty() && _offering != null && _offering.IsOfferedTo(taker.NetworkObject)
                && hand.Container.CanContainItem(_offering.ItemInHand) && InteractionExtensions.RangeCheck(interactionEvent);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _taken = null;
            Hand hand = HeldItems.GetActingHand(interactionEvent);
            Item item = _offering != null ? _offering.ItemInHand : null;
            if (hand == null || item == null)
            {
                return false;
            }

            // A stack that joins the one in the other hand is gone once it has: the line names the stack it joined.
            Hands taker = interactionEvent.Source.GetActorComponent<Hands>();
            Hand gathering = taker != null ? taker.GatheringHand(item) : null;
            _giver = _offering.GetComponentInParent<Hands>();
            _offering.ServerEndOffer();
            hand.Pickup(item);
            if (_offering.IsEmpty())
            {
                _taken = gathering != null ? gathering.ItemInHand : item;
            }

            return false;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            // The giver, not what was clicked: that may be the item itself.
            narration = _taken == null || _giver == null
                ? default
                : new InteractionNarration(OfferLines.Takes, Public,
                    InteractionNarration.ActorOf(interactionEvent), _giver.NetworkObject, _taken.NetworkObject);
            return !string.IsNullOrEmpty(narration.Key);
        }
    }
}
