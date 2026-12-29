using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using SS3D.Utils;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// What a swing strikes (the owner, 2026-12-08: "if I punch the ground I want that fist touching the ground"): the first
    /// thing the aim ray from the head meets (the floor, a wall, a body), past the body's own colliders and what it rides, when the
    /// swinging hand reaches it (<see cref="SwingReach"/>). The owner aims at the cursor's point and every other peer along the
    /// synced aim, so each sees the swing strike the same spot, near enough.
    /// </summary>
    public static class SwingTarget
    {
        /// <summary>How far along the aim the ray looks, metres: past anything a swing could reach.</summary>
        private const float RayLength = 3f;

        /// <summary>A surface facing up this much is one stood on, not a wall.</summary>
        private const float FloorNormal = 0.7f;

        /// <summary>The cursor this near someone's body is on them, metres.</summary>
        private const float CursorSlack = 0.06f;

        /// <summary>
        /// Where a swing by <paramref name="body"/> with <paramref name="hand"/> strikes, from its head along its combat aim; false
        /// with no aim. <paramref name="struck"/>: what it strikes, nothing for the floor.
        /// </summary>
        public static bool TryFind(Transform body, Hand hand, ProceduralHumanoidAnimator procedural, HumanoidIkController ik,
            out Vector3 target, out StruckKind struck)
        {
            target = default;
            struck = StruckKind.Nothing;
            return hand != null && ik != null && procedural != null && procedural.Rig != null && ik.TryGetCombatAimPoint(out Vector3 aim)
                && TryFind(body, procedural.Rig.Head.position, aim, SwingReach.Of(hand), out target, out struck,
                    SeatRegistry.VehicleOf(body.gameObject));
        }

        /// <summary>
        /// Where a swing by <paramref name="body"/> strikes, aimed from <paramref name="head"/> at <paramref name="aim"/>; false
        /// when nothing is within <paramref name="reach"/>, and the swing plays toward the aim as captured.
        /// </summary>
        /// <param name="struck">What it strikes, nothing for the floor.</param>
        /// <param name="ridden">What the body rides, which it swings over; null when it rides nothing.</param>
        public static bool TryFind(Transform body, Vector3 head, Vector3 aim, SwingReach reach, out Vector3 target, out StruckKind struck,
            Transform ridden = null)
        {
            target = default;
            struck = StruckKind.Nothing;
            Vector3 toAim = aim - head;
            float aimDistance = toAim.magnitude;
            if (body == null || aimDistance < 0.01f)
            {
                return false;
            }

            bool hits = LineOfSight.TryGetFirstHitIgnoring(head, toAim, RayLength, Physics.DefaultRaycastLayers, body, out RaycastHit hit,
                QueryTriggerInteraction.Ignore, ridden);
            bool covered;
            if (TryFindLiving(body, new Ray(head, toAim.normalized), hits, hit, out target, out Collider zone))
            {
                covered = reach.Covers(zone);
                struck = StruckKind.Body;
            }
            else if (IsOnSomeone(body, aim, reach, hits && hit.distance < aimDistance - CursorSlack ? hit.collider : null))
            {
                covered = true;
                target = aim;
                struck = StruckKind.Body;
            }
            else if (hits)
            {
                target = hit.point;
                struck = KindOf(hit);
                // The floor is struck where the aim meets it: its nearest point is under the feet.
                covered = struck == StruckKind.Nothing ? reach.Covers(target) : reach.Covers(hit.collider);
            }
            else
            {
                // Nothing in the way: the cursor's own point when it is that close (on a collider the ray does not see).
                target = aim;
                covered = aimDistance <= RayLength && reach.Covers(aim);
            }

            struck = covered ? struck : StruckKind.Nothing;
            return covered;
        }

        /// <summary>
        /// Someone the blow lands on, by the body zones the server's blow is judged by (<see cref="ZoneTargetResolver"/>): they are
        /// triggers, which the ray for everything else passes by, and lie inside the capsule it stops on, short of the body.
        /// </summary>
        private static bool TryFindLiving(Transform body, Ray aim, bool hits, RaycastHit hit, out Vector3 point, out Collider zone)
        {
            point = default;
            zone = null;
            if (!ZoneTargetResolver.TryResolveLivingTarget(aim, body.GetComponentInParent<HumanHealthController>(), RayLength, out LivingTarget living))
            {
                return false;
            }

            point = living.HitPoint;
            zone = living.Collider;
            Transform root = living.Human != null ? living.Human.transform : living.Creature.Root;
            return !hits || hit.collider.transform.IsChildOf(root) || Vector3.Distance(aim.origin, point) < hit.distance;
        }

        /// <summary>
        /// The cursor is on the side of someone within reach: from the head the ray only grazes them, and a step or a breath takes it
        /// past. Not when <paramref name="nearer"/>, what the ray meets before the cursor, is anything but them: a wall in between
        /// takes the blow.
        /// </summary>
        private static bool IsOnSomeone(Transform body, Vector3 cursor, SwingReach reach, Collider nearer)
        {
            int mask = LayerMask.GetMask("Characters", HealthLayers.BodyPartsLayerName);
            foreach (Collider touched in Physics.OverlapSphere(cursor, CursorSlack, mask, QueryTriggerInteraction.Collide))
            {
                if (!touched.transform.IsChildOf(body) && TryGetLivingRoot(touched, out Transform root)
                    && (nearer == null || nearer.transform.IsChildOf(root)) && reach.Covers(touched))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool TryGetLivingRoot(Collider touched, out Transform root)
        {
            HumanHealthController human = touched.GetComponentInParent<HumanHealthController>();
            ICreatureHealth creature = human == null ? touched.GetComponentInParent<ICreatureHealth>() : null;
            root = human != null ? human.transform : creature is { IsDead: false } ? creature.Root : null;
            return root != null;
        }

        private static StruckKind KindOf(RaycastHit hit)
        {
            // Before the item: one in someone's hands is part of them.
            if (hit.collider.GetComponentInParent<Entity>() != null || hit.collider.GetComponentInParent<ICreatureHealth>() != null)
            {
                return StruckKind.Body;
            }

            if (hit.collider.GetComponentInParent<Item>() != null)
            {
                return StruckKind.Item;
            }

            return IsFloor(hit) ? StruckKind.Nothing : StruckKind.Solid;
        }

        // Something lying or standing on the floor faces up too: a table, a machine.
        private static bool IsFloor(RaycastHit hit)
        {
            if (hit.normal.y < FloorNormal)
            {
                return false;
            }

            PlacedTileObject placed = hit.collider.GetComponentInParent<PlacedTileObject>();
            return placed == null || placed.Layer is TileLayer.Turf or TileLayer.Plenum;
        }
    }
}
