using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using SS3D.Utils;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// What a swing strikes (the owner, 2026-12-08: "if I punch the ground I want that fist touching the ground"): the first
    /// thing the aim ray from the head meets (the floor, a wall, a body), past the body's own colliders and what it rides, when it is within
    /// <see cref="ProceduralBodySettings.SwingTargetReach"/> of the body across the floor. The owner aims at the cursor's point
    /// and every other peer along the synced aim, so each sees the swing strike the same spot, near enough.
    /// </summary>
    public static class SwingTarget
    {
        /// <summary>How far along the aim the ray looks, metres: past anything a swing could reach.</summary>
        private const float RayLength = 3f;

        /// <summary>A surface facing up this much is one stood on, not a wall.</summary>
        private const float FloorNormal = 0.7f;

        /// <summary>
        /// Where a swing by <paramref name="body"/> strikes, from its head along its combat aim; false with no aim.
        /// <paramref name="connects"/>: it strikes something other than the floor.
        /// </summary>
        public static bool TryFind(Transform body, ProceduralHumanoidAnimator procedural, HumanoidIkController ik, out Vector3 target,
            out bool connects)
        {
            target = default;
            connects = false;
            return ik != null && procedural != null && procedural.Rig != null && ik.TryGetCombatAimPoint(out Vector3 aim)
                && TryFind(body, procedural.Rig.Head.position, aim, procedural.BodySettings.SwingTargetReach, out target,
                    out connects, SeatRegistry.VehicleOf(body.gameObject));
        }

        /// <summary>
        /// Where a swing by <paramref name="body"/> strikes, aimed from <paramref name="head"/> at <paramref name="aim"/>; false
        /// when nothing is within <paramref name="reach"/> of it across the floor, and the swing plays toward the aim as captured.
        /// </summary>
        public static bool TryFind(Transform body, Vector3 head, Vector3 aim, float reach, out Vector3 target) =>
            TryFind(body, head, aim, reach, out target, out _);

        /// <inheritdoc cref="TryFind(Transform, Vector3, Vector3, float, out Vector3)"/>
        /// <param name="connects">It strikes something other than the floor.</param>
        /// <param name="ridden">What the body rides, which it swings over; null when it rides nothing.</param>
        public static bool TryFind(Transform body, Vector3 head, Vector3 aim, float reach, out Vector3 target, out bool connects,
            Transform ridden = null)
        {
            target = default;
            connects = false;
            Vector3 toAim = aim - head;
            float aimDistance = toAim.magnitude;
            if (body == null || aimDistance < 0.01f)
            {
                return false;
            }

            if (LineOfSight.TryGetFirstHitIgnoring(head, toAim, RayLength, Physics.DefaultRaycastLayers, body, out RaycastHit hit,
                QueryTriggerInteraction.Ignore, ridden))
            {
                target = hit.point;
                connects = !IsFloor(hit) && Reaches(body.position, target, reach);
            }
            else
            {
                // Nothing in the way: the cursor's own point when it is that close (on a collider the ray does not see).
                if (aimDistance > RayLength)
                {
                    return false;
                }

                target = aim;
            }

            return Reaches(body.position, target, reach);
        }

        // Something lying or standing on the floor faces up too: a body, an item, a table.
        private static bool IsFloor(RaycastHit hit)
        {
            if (hit.normal.y < FloorNormal)
            {
                return false;
            }

            PlacedTileObject placed = hit.collider.GetComponentInParent<PlacedTileObject>();
            return (placed == null || placed.Layer is TileLayer.Turf or TileLayer.Plenum)
                && hit.collider.GetComponentInParent<Item>() == null
                && hit.collider.GetComponentInParent<Entity>() == null
                && hit.collider.GetComponentInParent<ICreatureHealth>() == null;
        }

        /// <summary>Whether <paramref name="point"/> is within <paramref name="reach"/> of a body standing at <paramref name="feet"/>, across the floor.</summary>
        public static bool Reaches(Vector3 feet, Vector3 point, float reach)
        {
            Vector3 across = point - feet;
            across.y = 0f;
            return across.sqrMagnitude <= reach * reach;
        }
    }
}
