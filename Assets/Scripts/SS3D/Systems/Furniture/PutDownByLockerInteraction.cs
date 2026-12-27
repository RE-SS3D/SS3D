using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// A click on an open locker with an item it has no room for: the item goes on the floor before it and the door stays
    /// open. In /tg/ a click with an item always puts it on the closet's tile, however much lies there, and never shuts the
    /// door; what is over the closet's capacity stays out when it shuts (<c>closets.dm</c>, <c>item_interaction</c> and
    /// <c>insert</c>).
    /// </summary>
    public sealed class PutDownByLockerInteraction : IPlaceInteraction
    {
        /// <summary>From the locker's middle to where the item is tossed, metres: past its front, on its own tile.</summary>
        private const float BeforeIt = 0.5f;

        /// <summary>From the locker's middle to just clear of its front, and how high the way there is looked along, metres.</summary>
        private const float ClearOfFront = 0.35f;
        private const float LookHeight = 0.5f;

        private readonly Locker _locker;
        private readonly AttachedContainer _container;

        public PutDownByLockerInteraction(Locker locker, AttachedContainer container)
        {
            _locker = locker;
            _container = container;
        }

        /// <summary>Store's own (<see cref="StoreInteraction"/>), over shutting the door: only one of the two is ever viable.</summary>
        public int Priority => 27;

        public string GetName(InteractionEvent interactionEvent) => "Put down";

        public Sprite GetIcon(InteractionEvent interactionEvent) =>
            Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Discard);

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _locker.IsOpen.Value
            && TryGetHeld(interactionEvent, out _, out Item item)
            && !item.TryGetComponent(out INotStoredByClick _)
            && !_container.CanContainItem(item)
            && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (!TryGetHeld(interactionEvent, out Hand hand, out Item item))
            {
                return false;
            }

            Transform locker = _locker.transform;
            Component body = hand.HandsController != null ? hand.HandsController : hand;
            if (!IsTossClear(locker, body.transform.position) && TryFindSpot(locker, item, out Vector3 spot))
            {
                hand.PlaceHeldItemOutOfHand(spot, ItemPlacement.WorldRotation(item, locker.eulerAngles.y));
                return false;
            }

            hand.DropToward(locker.position + (locker.forward * BeforeIt), item.transform.position);
            return false;
        }

        /// <summary>
        /// Whether a body at <paramref name="body"/> can toss an item before the locker: it stands level with that spot or
        /// further out. From behind or beside, the locker itself is in the way, a solid box even when open.
        /// </summary>
        public static bool IsTossClear(Transform locker, Vector3 body) =>
            Vector3.Dot(body - locker.position, locker.forward) >= BeforeIt;

        /// <summary>
        /// Where <paramref name="item"/> lies on the floor clear of the locker's front, turned as the locker is. False when a
        /// wall or furniture leaves no room for it there.
        /// </summary>
        public static bool TryFindSpot(Transform locker, Item item, out Vector3 spot)
        {
            Bounds size = DispenseSpot.AtRest(item, locker.eulerAngles.y);
            float halfWidth = DispenseSpot.HalfWidth(size);
            Vector3 farEdge = locker.position + (locker.forward * (ClearOfFront + (2f * halfWidth))) + (Vector3.up * LookHeight);
            Vector3 middle = locker.position + (locker.forward * (ClearOfFront + halfWidth));
            spot = DropRules.OnSurface(locker.position, middle, locker) - new Vector3(size.center.x, 0f, size.center.z);
            return DropRules.ClearOfWalls(locker.position, farEdge, locker) == farEdge;
        }

        private static bool TryGetHeld(InteractionEvent interactionEvent, out Hand hand, out Item item)
        {
            hand = interactionEvent.Source.GetRootSource() as Hand;
            item = hand != null ? hand.ItemInHand : null;
            return item != null && (interactionEvent.Source is not Item source || source == item);
        }
    }
}
