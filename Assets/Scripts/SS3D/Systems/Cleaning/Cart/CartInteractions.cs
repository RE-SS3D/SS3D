using System.Collections.Generic;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Assembly;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>Puts the held tool in its place on the cart. Offered for a full place too, which says so, or a click would drop the tool.</summary>
    public sealed class StoreOnCartInteraction : IPlaceInteraction, IHeldItemInteraction
    {
        private readonly JanitorialCart _cart;
        private readonly bool _mopInBucket;

        public StoreOnCartInteraction(JanitorialCart cart, bool mopInBucket)
        {
            _cart = cart;
            _mopInBucket = mopInBucket;
        }

        // Over pouring a spray bottle out and wetting a mop, but under wetting it when the bucket itself was clicked.
        public int Priority => _mopInBucket ? 44 : 46;

        public string GetName(InteractionEvent interactionEvent) => "Put on cart";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Transfer;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _cart != null && _cart.SlotFor(interactionEvent.Source as Item) != null && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _cart.ServerStore(interactionEvent.Source as Item, InteractionActor.Of(interactionEvent));
            return false;
        }
    }

    /// <summary>Puts any other small thing in the trash bag on a cart (/tg/'s right click).</summary>
    public sealed class PutInCartBagInteraction : IPlaceInteraction, IHeldItemInteraction, IMenuOnlyInteraction
    {
        private readonly CartSlot _bagSlot;

        public PutInCartBagInteraction(CartSlot bagSlot) => _bagSlot = bagSlot;

        private TrashBag Bag => _bagSlot != null ? SingleSlotOps.ItemIn<TrashBag>(_bagSlot.Container) : null;

        public string GetName(InteractionEvent interactionEvent) => "Put in the cart's bag";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Transfer;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            Bag != null && interactionEvent.Source is Item item && Bag.Contents.CanContainItem(item)
            && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            AttachedContainer bag = Bag != null ? Bag.Contents : null;
            if (SingleSlotOps.Insert(bag, interactionEvent.Source as Item))
            {
                StorageAudio.ServerPlayRustle(null, bag);
            }

            return false;
        }
    }

    /// <summary>Takes what is in one place on the cart into an empty hand.</summary>
    public class TakeFromCartInteraction : IInteraction
    {
        protected readonly CartSlot Slot;

        public TakeFromCartInteraction(CartSlot slot) => Slot = slot;

        public int Priority => 25;

        public InteractionId Id => InteractionId.Of(typeof(TakeFromCartInteraction), Slot.name);

        public virtual string GetName(InteractionEvent interactionEvent) => Slot.Stored != null ? "Take " + Slot.Stored.Name : "Take";

        public virtual Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Transfer;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            Slot != null && Slot.Stored != null && interactionEvent.Source is Hand hand && hand.IsEmpty()
            && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            SingleSlotOps.TakeInto(Slot.Stored, interactionEvent.Source as Hand);
            return false;
        }
    }

    /// <summary>
    /// The same with more on the cart: picked by its picture under the menu's Take, for a click could mean any of them.
    /// </summary>
    public sealed class PickFromCartInteraction : TakeFromCartInteraction, IMenuOnlyInteraction, IRadialCategoryProvider
    {
        private static readonly RadialCategorySegment[] UnderTake = { new("cart.take", "Take", InteractionIcons.Take) };

        public PickFromCartInteraction(CartSlot slot)
            : base(slot)
        {
        }

        public bool UsesPreviewIcon => Slot.Picture != null;

        public override string GetName(InteractionEvent interactionEvent) => Slot.Stored != null ? Slot.Stored.Name : "Take";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => Slot.Picture != null ? Slot.Picture : base.GetIcon(interactionEvent);

        public IReadOnlyList<RadialCategorySegment> GetRadialCategoryPath(InteractionEvent interactionEvent) => UnderTake;
    }

    /// <summary>/tg/ <c>crowbar_act</c>: tips the cart's bucket out over the floor, after a while.</summary>
    /// <remarks>Redeclares <see cref="IInteraction"/> so <see cref="Priority"/> reaches interface dispatch.</remarks>
    public sealed class DumpCartInteraction : DelayedInteraction, IInteraction, IToolInteraction
    {
        private const float Seconds = 5f;

        private readonly JanitorialCart _cart;

        public DumpCartInteraction(JanitorialCart cart)
        {
            _cart = cart;
            Delay = Seconds;
            CheckInterval = 0.1f;
        }

        public int Priority => 40;

        public override string GetName(InteractionEvent interactionEvent) => "Dump the bucket";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Fill;

        public override bool CanInteract(InteractionEvent interactionEvent) =>
            _cart != null && AssemblyToolCheck.MatchesTool(interactionEvent.Source as Item, AssemblyToolKind.Crowbar)
            && InteractionExtensions.RangeCheck(interactionEvent);

        public override IClientInteraction CreateClient(InteractionEvent interactionEvent) =>
            _cart.Bucket.IsEmpty ? null : base.CreateClient(interactionEvent);

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (!_cart.Bucket.IsEmpty)
            {
                return base.Start(interactionEvent, reference);
            }

            _cart.Warn(ActionMessageKeys.IsEmpty, InteractionActor.Of(interactionEvent), _cart.NetworkObject);
            return false;
        }

        public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
        {
        }

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference) => _cart.ServerDump();
    }
}
