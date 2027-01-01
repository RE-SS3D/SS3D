using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.AssetDatabases;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Cargo;
using SS3D.Systems.Combat;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Smoking
{
    /// <summary>
    /// A pack of cigarettes (smoking.md §5, /tg/ <c>storage/fancy.dm</c>): the use key flips it open and pulls one out with the
    /// other hand, and an empty hand takes one from it wherever it lies. It holds a count, not items, until one is taken. Once
    /// empty it has a coupon for Cargo on its back to tear off (<see cref="CargoCoupon"/>). <see cref="CigarettePackVisuals"/> shows the lid and what is left.
    /// </summary>
    public sealed class CigarettePack : InteractionTargetNetworkBehaviour, IExamineContentProvider, IExamineNameProvider,
        IExamineDescriptionProvider
    {
        /// <summary>/tg/'s <c>spawn_count</c>.</summary>
        public const int Capacity = 6;

        [SerializeField, Tooltip("What it is full of.")]
        private ObjectAssetReference _cigarette;

        private readonly SyncVar<byte> _left = new(Capacity);

        /// <summary>The back is torn off it.</summary>
        private readonly SyncVar<bool> _torn = new();

        private Item _item;

        public int Left => _left.Value;

        /// <summary>Empty, with its coupon still on.</summary>
        public bool HasLooseCoupon => _left.Value == 0 && !_torn.Value;

        internal Item Item => _item != null ? _item : _item = GetComponent<Item>();

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            new IInteraction[] { new TakeCigaretteInteraction(this, HeldItems.GetHeldItem(interactionEvent) == Item) };

        string IExamineNameProvider.ExamineName(string name) => _torn.Value
            ? ExamineText.Get(ExamineSmokingKeys.TornPack, ExamineSmokingKeys.TornPackFallback)
            : name;

        string IExamineDescriptionProvider.Describe(string staticDescription) => _torn.Value
            ? ExamineText.Get(ExamineSmokingKeys.TornPackDescription, ExamineSmokingKeys.TornPackDescriptionFallback)
            : staticDescription;

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (_torn.Value)
            {
                return;
            }

            sections.Add(new ExamineSection(ExamineText.GetAmount(ExamineSmokingKeys.CigarettesLeft, ExamineSmokingKeys.CigarettesLeftFallback,
                Left == 0, Left.ToString()), ExamineBand.Close));
            sections.Add(new ExamineSection(ExamineText.Get(ExamineSmokingKeys.PackCoupon, ExamineSmokingKeys.PackCouponFallback), ExamineBand.Close));
        }

        /// <summary>Server: tears the coupon off into <paramref name="hand"/>. The line to say of it.</summary>
        internal string ServerTear(Hand hand)
        {
            if (this.RefuseOnClient()) return null;
            if (hand == null || hand.ItemInHand != null || !hand.CanUseHand)
            {
                return ActionMessageKeys.OtherHandBusy;
            }

            if (!HasLooseCoupon || !CargoCoupon.ServerPrintFor(hand))
            {
                return SmokingLines.PackEmpty;
            }

            _torn.Value = true;
            return SmokingLines.Coupon;
        }

        /// <summary>Server: one goes into <paramref name="hand"/>. The line to say when it didn't, else null.</summary>
        internal string ServerTake(Hand hand)
        {
            if (this.RefuseOnClient()) return null;
            if (_left.Value == 0)
            {
                return SmokingLines.PackEmpty;
            }

            if (hand == null || hand.ItemInHand != null || !hand.CanUseHand)
            {
                return ActionMessageKeys.OtherHandBusy;
            }

            if (_cigarette != null && SubSystems.TryGet(out ItemSubSystem items) && items.SpawnItemInContainer(_cigarette.Id, hand.Container) != null)
            {
                _left.Value--;
            }

            return null;
        }
    }

    /// <summary>
    /// Pulls a cigarette from the pack in your hand with the other one, or with an empty hand from a pack anywhere you can get at:
    /// lying about, in the other hand, in a pocket or a bag.
    /// </summary>
    public sealed class TakeCigaretteInteraction : IInteraction, INarratedInteraction
    {
        private readonly CigarettePack _pack;
        private readonly bool _isHeld;
        private string _line;

        /// <param name="isHeld">The acting hand holds the pack.</param>
        public TakeCigaretteInteraction(CigarettePack pack, bool isHeld)
        {
            _pack = pack;
            _isHeld = isHeld;
        }

        /// <summary>The use key's verb on a held pack; else just below picking the pack up, which a click still does.</summary>
        public int Priority => _isHeld ? 60 : PickupInteraction.PickupPriority - 1;

        /// <summary>The use key on an empty pack.</summary>
        private bool IsTearing => _isHeld && _pack.HasLooseCoupon;

        public InteractionClip Clip => _isHeld ? InteractionClip.TakeCigarette : InteractionClip.PickUp;

        public string GetName(InteractionEvent interactionEvent) => IsTearing ? "Tear off the coupon" : "Take a cigarette";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            Hand hand = HeldItems.GetActingHand(interactionEvent);
            return hand != null
                && (hand.ItemInHand == _pack.Item || (hand.ItemInHand == null && SmokerBody.CanGetAt(interactionEvent, _pack, _pack.Item)));
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            Hand hand = HeldItems.GetActingHand(interactionEvent);
            Hand taking = hand != null && hand.ItemInHand == _pack.Item ? TwoHandedWeaponRules.FindOtherHand(hand.GetComponentInParent<Hands>(), hand) : hand;
            _line = IsTearing ? _pack.ServerTear(taking) : _pack.ServerTake(taking);
            return false;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = _line == null ? default : new InteractionNarration(_line, (byte)ActionVisibility.TargetOnly, null,
                InteractionNarration.ActorOf(interactionEvent), _pack.NetworkObject);
            return _line != null;
        }
    }
}
