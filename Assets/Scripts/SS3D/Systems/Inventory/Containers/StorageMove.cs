using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>One transfer's reach: where it goes, which hand does it, and whether it puts the item away.</summary>
    public readonly struct StorageMove
    {
        public StorageMove(StorageSpot spot, Hand hand, bool storing, Vector3 point)
        {
            Spot = spot;
            Hand = hand;
            Storing = storing;
            Point = point;
        }

        public StorageSpot Spot { get; }
        public Hand Hand { get; }
        public bool Storing { get; }
        /// <summary>For <see cref="StorageSpot.World"/>: where the container stands.</summary>
        public Vector3 Point { get; }
        public float ContactSeconds => BodyStorageSpots.Of(Spot).ContactSeconds;
    }
}
