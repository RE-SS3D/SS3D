using UnityEngine;

namespace SS3D.Utils
{
    /// <summary>
    /// Shared occlusion raycast for Drop, local speech, combat cover, and other consumers.
    /// One raycast system — do not fork parallel Physics.Raycast LOS checks.
    /// </summary>
    public static class LineOfSight
    {
        /// <summary>
        /// True when nothing on <paramref name="mask"/> intersects the segment from
        /// <paramref name="origin"/> to <paramref name="end"/> (exclusive of zero-length).
        /// </summary>
        public static bool HasLineOfSight(Vector3 origin, Vector3 end, LayerMask mask, out RaycastHit blockHit,
            QueryTriggerInteraction triggers = QueryTriggerInteraction.UseGlobal)
        {
            Vector3 delta = end - origin;
            float distance = delta.magnitude;
            if (distance <= 0f)
            {
                blockHit = default;
                return true;
            }

            Vector3 direction = delta / distance;
            if (Physics.Raycast(origin, direction, out blockHit, distance, mask, triggers))
            {
                return false;
            }

            blockHit = default;
            return true;
        }

        /// <summary>
        /// True when nothing on <paramref name="mask"/> intersects within
        /// <paramref name="distance"/> along <paramref name="direction"/>.
        /// </summary>
        public static bool HasLineOfSight(
            Vector3 origin,
            Vector3 direction,
            float distance,
            LayerMask mask,
            out RaycastHit blockHit)
        {
            if (distance <= 0f)
            {
                blockHit = default;
                return true;
            }

            Vector3 dir = direction.sqrMagnitude > 0f ? direction.normalized : Vector3.forward;
            if (Physics.Raycast(origin, dir, out blockHit, distance, mask))
            {
                return false;
            }

            blockHit = default;
            return true;
        }

        /// <summary>
        /// First hit along a ray, or false if nothing is hit within max distance.
        /// </summary>
        public static bool TryGetFirstHit(
            Vector3 origin,
            Vector3 direction,
            float maxDistance,
            LayerMask mask,
            out RaycastHit hit,
            QueryTriggerInteraction triggers = QueryTriggerInteraction.UseGlobal)
        {
            Vector3 dir = direction.sqrMagnitude > 0f ? direction.normalized : Vector3.forward;
            return Physics.Raycast(origin, dir, out hit, maxDistance, mask, triggers);
        }

        private static readonly RaycastHit[] HitBuffer = new RaycastHit[32];

        /// <summary>How close to a collider's surface still counts as inside it (<see cref="HasLineOfSightInto"/>, metres).</summary>
        private const float InsideSlack = 0.05f;

        /// <summary>
        /// <see cref="HasLineOfSight(Vector3, Vector3, LayerMask, out RaycastHit, QueryTriggerInteraction)"/> to a point inside
        /// something solid: the colliders <paramref name="end"/> lies in don't block it (a closed door's own leaves, for the
        /// sound the door makes), and neither do triggers.
        /// </summary>
        public static bool HasLineOfSightInto(Vector3 origin, Vector3 end, LayerMask mask)
        {
            Vector3 delta = end - origin;
            float distance = delta.magnitude;
            if (distance <= 0f)
            {
                return true;
            }

            int count = Physics.RaycastNonAlloc(origin, delta / distance, HitBuffer, distance, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (!Contains(HitBuffer[i].collider, end))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// <see cref="HasLineOfSight(Vector3, Vector3, LayerMask, out RaycastHit, QueryTriggerInteraction)"/> between two
        /// bodies: colliders under <paramref name="ignoreA"/> or <paramref name="ignoreB"/> don't block it (a head the ray
        /// leaves or enters when someone faces away), and neither do triggers (an airlock's opening volume). With
        /// <paramref name="blocks"/>, only the colliders it accepts block (speech passes furniture but not walls).
        /// </summary>
        public static bool HasLineOfSightIgnoring(Vector3 origin, Vector3 end, LayerMask mask, Transform ignoreA, Transform ignoreB,
            System.Func<Collider, bool> blocks = null)
        {
            Vector3 delta = end - origin;
            float distance = delta.magnitude;
            if (distance <= 0f)
            {
                return true;
            }

            int count = Physics.RaycastNonAlloc(origin, delta / distance, HitBuffer, distance, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider collider = HitBuffer[i].collider;
                Transform hit = collider.transform;
                if ((ignoreA == null || !hit.IsChildOf(ignoreA)) && (ignoreB == null || !hit.IsChildOf(ignoreB))
                    && (blocks == null || blocks(collider)))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Whether the point lies in the collider. A non-convex mesh can't be asked, so it never does.</summary>
        private static bool Contains(Collider collider, Vector3 point)
        {
            bool askable = collider is BoxCollider or SphereCollider or CapsuleCollider or MeshCollider { convex: true };
            return askable && (collider.ClosestPoint(point) - point).sqrMagnitude <= InsideSlack * InsideSlack;
        }

        /// <summary>
        /// <see cref="TryGetFirstHit"/> that passes through colliders under <paramref name="ignoreRoot"/> (the looker's own
        /// body: a ray from the eyes to the floor nearby otherwise stops on the head or chest) or <paramref name="ignoreOther"/>.
        /// </summary>
        public static bool TryGetFirstHitIgnoring(
            Vector3 origin,
            Vector3 direction,
            float maxDistance,
            LayerMask mask,
            Transform ignoreRoot,
            out RaycastHit hit,
            QueryTriggerInteraction triggers = QueryTriggerInteraction.UseGlobal,
            Transform ignoreOther = null)
        {
            Vector3 dir = direction.sqrMagnitude > 0f ? direction.normalized : Vector3.forward;
            int count = Physics.RaycastNonAlloc(origin, dir, HitBuffer, maxDistance, mask, triggers);
            hit = default;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit candidate = HitBuffer[i];
                if (candidate.distance >= nearest
                    || (ignoreRoot != null && candidate.collider.transform.IsChildOf(ignoreRoot))
                    || (ignoreOther != null && candidate.collider.transform.IsChildOf(ignoreOther)))
                {
                    continue;
                }

                nearest = candidate.distance;
                hit = candidate;
            }

            return nearest < float.PositiveInfinity;
        }
    }
}
