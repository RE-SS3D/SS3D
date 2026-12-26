using SS3D.Core;
using SS3D.Systems.Entities.Shoving;
using SS3D.Systems.Inventory.Items;
using SS3D.Utils;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// A swing that lands on a loose item (the owner, 2026-12-25): it is knocked away from the swinger, and
    /// <see cref="HitSquash"/> squashes it on every screen. An item fixed in place only squashes.
    /// </summary>
    public static class MeleeItemHit
    {
        /// <summary>A struck item's speed against a shoved one's (<see cref="ShoveRules.ItemSpeed"/>).</summary>
        public const float SpeedOverShove = 1.2f;

        /// <summary>How fast it tumbles over the way it was hit, radians per second at 1 kg or less.</summary>
        public const float Tumble = 8f;

        /// <summary>How far off the aim an item is still hit, metres: a pen is thinner than a cursor.</summary>
        private const float AimRadius = 0.06f;

        /// <summary>How far past the first surface the aim meets an item is still hit, metres.</summary>
        private const float SurfaceSlack = 0.1f;

        /// <summary>How far before the first surface the way to an item is checked from, metres.</summary>
        private const float SurfaceGap = 0.02f;

        /// <summary>
        /// The nearest loose item along <paramref name="aim"/> that nothing solid stands in front of,
        /// <paramref name="swinger"/>'s own body aside.
        /// </summary>
        /// <param name="ridden">What the swinger rides, which they swing over; null when they ride nothing.</param>
        public static bool TryFind(Ray aim, float maxDistance, Transform swinger, out Item item, out Collider surface,
            Transform ridden = null)
        {
            item = null;
            surface = null;
            int mask = StationBounds.WithoutCeiling(Physics.DefaultRaycastLayers);
            float first = maxDistance;
            foreach (RaycastHit hit in Physics.RaycastAll(aim, maxDistance, mask, QueryTriggerInteraction.Ignore))
            {
                if (!IsOwn(hit.collider, swinger, ridden))
                {
                    first = Mathf.Min(first, hit.distance);
                }
            }

            float limit = Mathf.Min(maxDistance, first + SurfaceSlack);
            Vector3 before = aim.GetPoint(Mathf.Max(0f, first - SurfaceGap));
            float nearest = float.MaxValue;
            foreach (RaycastHit hit in Physics.SphereCastAll(aim, AimRadius, limit, mask, QueryTriggerInteraction.Ignore))
            {
                if (hit.distance >= nearest || IsOwn(hit.collider, swinger, ridden))
                {
                    continue;
                }

                Item found = hit.collider.GetComponentInParent<Item>();
                if (found != null && found.Holder.Kind == HolderKind.None && IsOpenTo(before, hit.collider, found, swinger, ridden, mask))
                {
                    nearest = hit.distance;
                    item = found;
                    surface = hit.collider;
                }
            }

            return item != null;
        }

        /// <summary>Whether a surface is the swinger's own body or what they ride: their swing passes both.</summary>
        internal static bool IsOwn(Collider surface, Transform swinger, Transform ridden) =>
            surface.transform.IsChildOf(swinger) || (ridden != null && surface.transform.IsChildOf(ridden));

        /// <summary>Nothing solid between where the aim stops and the item: one against the far side of a window isn't hit.</summary>
        private static bool IsOpenTo(Vector3 before, Collider surface, Item item, Transform swinger, Transform ridden, int mask)
        {
            Vector3 way = surface.NearestPoint(before) - before;
            foreach (RaycastHit hit in Physics.RaycastAll(before, way, way.magnitude, mask, QueryTriggerInteraction.Ignore))
            {
                if (!hit.collider.transform.IsChildOf(item.transform) && !IsOwn(hit.collider, swinger, ridden))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Server: knocks <paramref name="item"/> away from <paramref name="swinger"/>. Returns the way it was hit, flat.</summary>
        public static Vector3 ServerStrike(Item item, Transform swinger)
        {
            Vector3 blow = ShoveRules.Direction(swinger.position, item.transform.position, swinger.forward);
            if (!item.Dragged)
            {
                ItemShove.ServerKnock(item, blow, SpeedOverShove, Tumble);
            }

            return blow;
        }
    }
}
