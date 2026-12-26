using FishNet.Object;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// Where a bullet hole goes, as sent to clients. On something that moves (an item, or furniture that slides or is dragged)
    /// it is told in that object's own space: a holed gas tank flies off at once, so by the time a client hears of the hole the
    /// place it was shot at is empty air.
    /// </summary>
    public struct BulletHoleMark
    {
        // How far either side of the impact to look for what it landed on.
        private const float ProbeDistance = 0.05f;

        /// <summary>Told in <see cref="Surface"/>'s space. True with no surface once that is gone here: then there is no hole.</summary>
        public bool Rides;
        public NetworkObject Surface;
        public Vector3 Point;
        public Vector3 Normal;

        /// <summary>Server: the mark of an impact, before what it hit has moved.</summary>
        public static BulletHoleMark At(Vector3 point, Vector3 normal) => On(MoverAt(point, normal), point, normal);

        /// <summary>The mark on <paramref name="surface"/>, or in the world when that is null.</summary>
        public static BulletHoleMark On(NetworkObject surface, Vector3 point, Vector3 normal)
        {
            bool rides = surface != null;
            return new BulletHoleMark
            {
                Rides = rides,
                Surface = surface,
                Point = rides ? surface.transform.InverseTransformPoint(point) : point,
                Normal = rides ? surface.transform.InverseTransformDirection(normal) : normal,
            };
        }

        /// <summary>Where it is now, and what it rides (null on what stands still). False when what it was on is gone.</summary>
        public readonly bool TryPlace(out Vector3 point, out Vector3 normal, out Transform rides)
        {
            rides = Rides && Surface != null ? Surface.transform : null;
            point = rides != null ? rides.TransformPoint(Point) : Point;
            normal = rides != null ? rides.TransformDirection(Normal) : Normal;
            return !Rides || rides != null;
        }

        private static NetworkObject MoverAt(Vector3 point, Vector3 normal)
        {
            if (!Physics.Raycast(point + (normal * ProbeDistance), -normal, out RaycastHit hit, 2f * ProbeDistance, ~0,
                    QueryTriggerInteraction.Ignore))
            {
                return null;
            }

            Item item = hit.collider.GetComponentInParent<Item>();
            if (item != null)
            {
                return item.NetworkObject;
            }

            Draggable draggable = hit.collider.GetComponentInParent<Draggable>();
            return draggable != null ? draggable.NetworkObject : null;
        }
    }
}
