using SS3D.Core;
using SS3D.Systems.Entities.Shoving;
using SS3D.Systems.Inventory.Items;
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

        /// <summary>
        /// The nearest loose item along <paramref name="aim"/> that nothing solid stands in front of,
        /// <paramref name="swinger"/>'s own body aside.
        /// </summary>
        public static bool TryFind(Ray aim, float maxDistance, Transform swinger, out Item item, out Collider surface)
        {
            item = null;
            surface = null;
            int mask = StationBounds.WithoutCeiling(Physics.DefaultRaycastLayers);
            float limit = maxDistance;
            foreach (RaycastHit hit in Physics.RaycastAll(aim, maxDistance, mask, QueryTriggerInteraction.Ignore))
            {
                if (!hit.collider.transform.IsChildOf(swinger))
                {
                    limit = Mathf.Min(limit, hit.distance + SurfaceSlack);
                }
            }

            float nearest = float.MaxValue;
            foreach (RaycastHit hit in Physics.SphereCastAll(aim, AimRadius, limit, mask, QueryTriggerInteraction.Ignore))
            {
                if (hit.distance >= nearest || hit.collider.transform.IsChildOf(swinger))
                {
                    continue;
                }

                Item found = hit.collider.GetComponentInParent<Item>();
                if (found != null && found.Holder.Kind == HolderKind.None)
                {
                    nearest = hit.distance;
                    item = found;
                    surface = hit.collider;
                }
            }

            return item != null;
        }

        /// <summary>Server: knocks <paramref name="item"/> away from <paramref name="swinger"/>. Returns the way it was hit, flat.</summary>
        public static Vector3 ServerStrike(Item item, Transform swinger)
        {
            Vector3 blow = ShoveRules.Direction(swinger.position, item.transform.position, swinger.forward);
            if (!item.Dragged && item.TryGetComponent(out Rigidbody body) && !body.isKinematic)
            {
                float speed = ShoveRules.ItemSpeed(body.mass) * SpeedOverShove;
                Vector3 change = (blow + (Vector3.up * ShoveRules.ItemLift)) * speed;
                Vector3 spin = Vector3.Cross(Vector3.up, blow) * (Tumble / Mathf.Max(1f, body.mass));
                item.ServerLaunch(body.linearVelocity + change, body.angularVelocity + spin);
            }

            return blow;
        }
    }
}
