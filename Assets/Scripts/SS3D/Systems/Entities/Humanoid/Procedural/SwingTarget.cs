using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// What a swing strikes (the owner, 2026-12-08: "if I punch the ground I want that fist touching the ground"): the first
    /// thing the aim ray from the head meets (the floor, a wall, a body), past the body's own colliders, when it is within
    /// <see cref="ProceduralBodySettings.SwingTargetReach"/> of the body across the floor. The owner aims at the cursor's point
    /// and every other peer along the synced aim, so each sees the swing strike the same spot, near enough.
    /// </summary>
    public static class SwingTarget
    {
        /// <summary>How far along the aim the ray looks, metres: past anything a swing could reach.</summary>
        private const float RayLength = 3f;

        private static readonly RaycastHit[] Hits = new RaycastHit[16];

        /// <summary>Where a swing by <paramref name="body"/> strikes, from its head along its combat aim; false with no aim.</summary>
        public static bool TryFind(Transform body, ProceduralHumanoidAnimator procedural, HumanoidIkController ik, out Vector3 target)
        {
            target = default;
            return ik != null && procedural != null && procedural.Rig != null && ik.TryGetCombatAimPoint(out Vector3 aim)
                && TryFind(body, procedural.Rig.Head.position, aim, procedural.BodySettings.SwingTargetReach, out target);
        }

        /// <summary>
        /// Where a swing by <paramref name="body"/> strikes, aimed from <paramref name="head"/> at <paramref name="aim"/>; false
        /// when nothing is within <paramref name="reach"/> of it across the floor, and the swing plays toward the aim as captured.
        /// </summary>
        public static bool TryFind(Transform body, Vector3 head, Vector3 aim, float reach, out Vector3 target)
        {
            target = default;
            Vector3 toAim = aim - head;
            float aimDistance = toAim.magnitude;
            if (body == null || aimDistance < 0.01f)
            {
                return false;
            }

            int count = Physics.RaycastNonAlloc(head, toAim / aimDistance, Hits, RayLength, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = Hits[i];
                if (hit.distance < nearest && !hit.collider.transform.IsChildOf(body))
                {
                    nearest = hit.distance;
                    target = hit.point;
                }
            }

            if (float.IsPositiveInfinity(nearest))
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

        /// <summary>Whether <paramref name="point"/> is within <paramref name="reach"/> of a body standing at <paramref name="feet"/>, across the floor.</summary>
        public static bool Reaches(Vector3 feet, Vector3 point, float reach)
        {
            Vector3 across = point - feet;
            across.y = 0f;
            return across.sqrMagnitude <= reach * reach;
        }
    }
}
