using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Holding out what is in the hand to someone, who takes it with an empty hand (inventory-storage.md §9; /tg/
    /// <c>living_item_handling.dm</c> <c>give</c>). The server ends the offer once it no longer stands
    /// (<see cref="OfferRules"/>); every client holds the arm out for as long as it lasts.
    /// </summary>
    public partial class Hand : IBodySourceExtension
    {
        /// <summary>Whom the held item is offered to; null while it is offered to nobody.</summary>
        private readonly SyncVar<NetworkObject> _offeredTo = new();

        /// <summary>Server: what was offered. Anything else in the hand is not.</summary>
        private Item _offeredItem;

        /// <summary>This client holds the arm out for the offer.</summary>
        private bool _isArmOut;

        private OfferItemInteraction _offer;

        /// <summary>It holds something out to someone, so its arm is taken; the other one is not.</summary>
        public bool IsOffering => _offeredTo.Value != null && !IsEmpty();

        private Hands Body => HandsController != null ? HandsController : GetComponentInParent<Hands>();

        /// <summary>The hand of <paramref name="giver"/> that holds something out to <paramref name="taker"/>, or null.</summary>
        public static Hand OfferingTo(Hands giver, NetworkObject taker)
        {
            if (giver == null || taker == null)
            {
                return null;
            }

            foreach (Hand hand in giver.PlayerHands)
            {
                if (hand != null && hand.IsOfferedTo(taker))
                {
                    return hand;
                }
            }

            return null;
        }

        public bool IsOfferedTo(NetworkObject taker) => taker != null && _offeredTo.Value == taker && !IsEmpty();

        /// <summary>Server: holds the item in this hand out to <paramref name="taker"/>. A body offers one thing at a time.</summary>
        public void ServerOffer(Hands taker)
        {
            if (this.RefuseOnClient()) return;
            foreach (Hand hand in Body.PlayerHands)
            {
                hand.ServerEndOffer();
            }

            _offeredItem = ItemInHand;
            _offeredTo.Value = taker.NetworkObject;
        }

        /// <summary>Server: the hand comes back with whatever it holds.</summary>
        public void ServerEndOffer()
        {
            if (this.RefuseOnClient()) return;
            _offeredItem = null;
            _offeredTo.Value = null;
        }

        /// <summary>
        /// Offering the held item to the person clicked, or with an empty hand taking what they hold out. On the hand itself, so
        /// that it is asked whatever the hand holds.
        /// </summary>
        void IInteractionSourceExtension.GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            Hands body = Body;
            if (body == null)
            {
                return;
            }

            foreach (IInteractionTarget target in targets)
            {
                InteractionEvent onTarget = context.WithTarget(target);
                if (!OfferItemInteraction.TryGetOther(onTarget, out Hands other))
                {
                    continue;
                }

                Hand offering = IsEmpty() ? OfferingTo(other, body.NetworkObject) : null;
                IInteraction interaction = offering != null ? new TakeOfferedInteraction(offering) : _offer ??= new OfferItemInteraction();
                if (interaction.CanInteract(onTarget))
                {
                    interactions.Add(new InteractionEntry(target, interaction));
                }

                return;
            }
        }

        private void TickOffer()
        {
            NetworkObject taker = _offeredTo.Value;
            if (ReferenceEquals(taker, null) && !_isArmOut)
            {
                return;
            }

            if (IsServerInitialized && !OfferStands(taker))
            {
                ServerEndOffer();
                taker = null;
            }

            if (IsClientInitialized)
            {
                HoldArmOut(taker);
            }
        }

        /// <summary>A body that dies loses its <see cref="Hands"/> before its hands are gone, which ends the offer too.</summary>
        private bool OfferStands(NetworkObject taker)
        {
            Hands body = Body;
            return body != null && taker != null && taker.IsSpawned && taker.TryGetComponent(out Hands hands)
                && OfferRules.Stands(_offeredItem != null && ItemInHand == _offeredItem, CanActNow(), BodyAttention.IsInHelp(body),
                    OfferItemInteraction.HasUsableHand(hands), MetresBetween(body, hands));
        }

        /// <summary>From the middle of the giver to the nearest part of the taker: one on the floor is clicked at the head or the feet.</summary>
        private static float MetresBetween(Hands giver, Hands taker)
        {
            Vector3 from = giver.transform.position;
            return Vector3.ProjectOnPlane(InteractionExtensions.NearestReachPoint(taker.gameObject, from) - from, Vector3.up).magnitude;
        }

        /// <summary>
        /// The pointing arm, which keeps its grip on what the hand holds. It stays down when it could not point either (both
        /// hands on a gun), and the gesture itself lets a point, a reach or a swing have it first.
        /// </summary>
        private void HoldArmOut(NetworkObject taker)
        {
            Hands body = Body;
            HumanoidPointGesture gesture = GetComponentInParent<HumanoidPointGesture>();
            bool isOut = taker != null && body != null && gesture != null && BodyAttention.MayRaiseArm(body, this, armFree: true)
                && OfferRules.ArmIsOut(gesture.transform.forward, taker.transform.position - gesture.transform.position);
            if (isOut)
            {
                gesture.HoldOut(Side, taker.transform.position + (Vector3.up * OfferRules.HandHeight));
            }
            else if (_isArmOut && gesture != null)
            {
                gesture.StopHoldingOut();
            }

            _isArmOut = isOut;
        }
    }
}
