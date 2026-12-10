using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>On each peer, one storage move as seen: the reach to the spot and, putting away, the item going into it.</summary>
    internal static class StorageMoveView
    {
        /// <summary>
        /// Reaches <paramref name="body"/>'s hand to the spot (<paramref name="point"/> for a container in the world). Putting
        /// away, <paramref name="item"/> shrinks into it (where this peer <paramref name="presents"/> it) and the hand tucks
        /// it in instead of tossing it.
        /// </summary>
        public static void Show(Component body, Item item, StorageSpot spot, bool rightHand, bool storing, Vector3 point,
            bool presents = true)
        {
            float contact = BodyStorageSpots.Of(spot).ContactSeconds;
            if (body.TryGetComponent(out HumanoidReachIk reach))
            {
                if (spot == StorageSpot.World)
                {
                    reach.Reach(point, rightHand, contact);
                }
                else
                {
                    reach.ReachForStorage(spot, rightHand, contact);
                }
            }

            if (!storing)
            {
                return;
            }

            if (body.TryGetComponent(out HumanoidHandRelease release))
            {
                release.ExpectStore(rightHand ? HandSide.Right : HandSide.Left, contact);
            }

            // Only on the display's grip pivot: any other parent is a bone, which must never be scaled. An item this peer
            // does not show in a hand yet (put away before it arrived) shrinks once it does. A server with no screen shrinks
            // nothing, and neither does anything going into an open locker, where it stays in sight.
            if (!presents)
            {
                return;
            }

            if (ContainerItemDisplay.TryGetPivot(item, out Transform pivot))
            {
                HeldItemScaleTween.ShrinkBy(pivot, contact);
            }
            else
            {
                ItemStorageHistory.ShrinkOnArrival(item, contact);
            }
        }

        /// <summary>The move did not happen: the item is its own size again, and letting go of it is a toss once more.</summary>
        public static void Cancel(Component body, Item item)
        {
            ItemStorageHistory.ForgetShrink(item);
            if (ContainerItemDisplay.TryGetPivot(item, out Transform pivot))
            {
                HeldItemScaleTween.Restore(pivot);
            }

            if (body.TryGetComponent(out HumanoidHandRelease release))
            {
                release.ForgetStores();
            }
        }
    }
}
