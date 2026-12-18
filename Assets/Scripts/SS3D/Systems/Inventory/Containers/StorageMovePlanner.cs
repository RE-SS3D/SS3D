using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Which inventory transfers take a reach, and where it goes: one end must be one of the body's own hands, the other
    /// storage (worn, held or in the world). Hand to hand, clothing slots and panel to panel move at once.
    /// </summary>
    public static class StorageMovePlanner
    {
        /// <summary>How many carried items deep a storage container is looked for on the body.</summary>
        private const int MaxNesting = 8;

        /// <summary>The body's hand holding through <paramref name="container"/>, or null when it is none of them.</summary>
        public static Hand HandOf(Hands hands, AttachedContainer container)
        {
            if (hands == null || container == null)
            {
                return null;
            }

            foreach (Hand hand in hands.PlayerHands)
            {
                if (hand != null && hand.Container == container)
                {
                    return hand;
                }
            }

            return null;
        }

        /// <summary>
        /// The reach a transfer from <paramref name="from"/> to <paramref name="to"/> takes, or false when it moves at once.
        /// <paramref name="onBody"/> are the body's own slots; <paramref name="asServer"/> says which side's record of an
        /// item's container to follow.
        /// </summary>
        public static bool TryPlan(Hands hands, IList<AttachedContainer> onBody, bool asServer, AttachedContainer from,
            AttachedContainer to, out StorageMove move)
        {
            move = default;
            Hand source = HandOf(hands, from);
            Hand target = HandOf(hands, to);
            if (from == null || to == null || (source == null) == (target == null))
            {
                return false;
            }

            bool storing = source != null;
            Hand hand = storing ? source : target;
            AttachedContainer storage = storing ? to : from;
            if (!TryFindSpot(storage, hand, onBody, asServer, out StorageSpot spot))
            {
                return false;
            }

            move = new StorageMove(spot, hand, storing, WorldPoint(storage), OpenStorage.IsOpen(storage));
            return true;
        }

        /// <summary>
        /// Where the hand goes for a container out in the world: the middle of the solid body holding it (a locker's, not its
        /// floor origin; a bag on the floor stays on the floor).
        /// </summary>
        private static Vector3 WorldPoint(AttachedContainer storage)
        {
            for (Transform at = storage.transform; at != null; at = at.parent)
            {
                if (at.TryGetComponent(out Collider solid) && solid.enabled && !solid.isTrigger)
                {
                    return solid.bounds.center;
                }
            }

            return storage.transform.position;
        }

        /// <summary>
        /// Where the storage is: walks out through the items holding it to a slot of this body. False for a clothing slot,
        /// which equips at once.
        /// </summary>
        private static bool TryFindSpot(AttachedContainer storage, Hand acting, IList<AttachedContainer> onBody, bool asServer,
            out StorageSpot spot)
        {
            AttachedContainer slot = storage;
            for (int depth = 0; slot != null && depth < MaxNesting; depth++)
            {
                if (onBody.Contains(slot))
                {
                    if (slot == storage && !BodyStorageSpots.IsStorageSlot(slot.Type) && slot.Type != ContainerType.Hand)
                    {
                        spot = default;
                        return false;
                    }

                    spot = BodyStorageSpots.For(slot.Type, acting.Side == HandSide.Right);
                    // Storage held in the acting hand itself has nowhere to reach to.
                    return slot.Type != ContainerType.Hand || slot != acting.Container;
                }

                Item holder = slot.GetComponentInParent<Item>();
                slot = holder == null ? null : asServer ? holder.Container : holder.AppliedHolder;
            }

            spot = StorageSpot.World;
            return true;
        }
    }
}
