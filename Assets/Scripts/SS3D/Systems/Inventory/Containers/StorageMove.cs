using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>One put-away's reach: where it goes and which hand does it.</summary>
    public readonly struct StorageMove
    {
        public StorageMove(StorageSpot spot, Hand hand, Vector3 point, bool inPlainView = false)
        {
            Spot = spot;
            Hand = hand;
            Point = point;
            InPlainView = inPlainView;
        }

        public StorageSpot Spot { get; }
        public Hand Hand { get; }
        /// <summary>For <see cref="StorageSpot.World"/>: where the container stands.</summary>
        public Vector3 Point { get; }
        /// <summary>The storage is open and shows its items (<see cref="OpenStorage"/>): what goes in doesn't shrink away.</summary>
        public bool InPlainView { get; }
        public float ContactSeconds => BodyStorageSpots.Of(Spot).ContactSeconds;
    }
}
