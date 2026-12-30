using System.Collections.Generic;
using SS3D.Core;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// Server: puts a body beside what held it (<see cref="IBodyStow"/>: a disposal unit, a locker), at the first spot with
    /// room to stand that no wall cuts off.
    /// </summary>
    public static class BodyExit
    {
        private const float Radius = 0.25f;
        private const float LowestPoint = 0.3f;
        private const float HighestPoint = 1.6f;

        /// <summary>The height of the line from the holder that a wall or window breaks, metres.</summary>
        private const float LineHeight = 0.9f;

        /// <summary>
        /// Puts <paramref name="body"/>, no longer stowed, at the first free one of <paramref name="spots"/> (in
        /// <paramref name="holder"/>'s space), facing away from the holder; one lying knocked down keeps lying.
        /// </summary>
        public static void Put(GameObject body, Transform holder, IReadOnlyList<Vector3> spots)
        {
            Vector3 spot = Find(body, holder, spots);
            if (body.TryGetComponent(out Ragdoll ragdoll) && ragdoll.IsKnockedDown)
            {
                StowRegistry.Place(body, spot);
                return;
            }

            Vector3 away = spot - holder.position;
            away.y = 0f;
            BodyMover.ServerTeleport(body, spot, Quaternion.LookRotation(away.sqrMagnitude > 0.01f ? away : Forward(holder)));
        }

        /// <summary>The first spot that is free, else the first one on this side of the walls, else the first.</summary>
        private static Vector3 Find(GameObject body, Transform holder, IReadOnlyList<Vector3> spots)
        {
            // The one let out just before may stand on a spot.
            Physics.SyncTransforms();
            Quaternion facing = Quaternion.LookRotation(Forward(holder));
            Vector3? reachable = null;
            foreach (Vector3 local in spots)
            {
                Vector3 spot = holder.position + (facing * local);
                if (IsCutOff(body, holder, spot))
                {
                    continue;
                }

                if (HasRoom(body, holder, spot))
                {
                    return spot;
                }

                reachable ??= spot;
            }

            return reachable ?? holder.position + (facing * spots[0]);
        }

        private static bool IsCutOff(GameObject body, Transform holder, Vector3 spot)
        {
            Vector3 from = holder.position + (Vector3.up * LineHeight);
            Vector3 way = spot + (Vector3.up * LineHeight) - from;
            foreach (RaycastHit hit in Physics.RaycastAll(from, way.normalized, way.magnitude, StationBounds.WithoutCeiling(~0),
                QueryTriggerInteraction.Ignore))
            {
                // Someone standing there takes up the spot, but isn't a wall.
                if (!IsPartOf(hit.transform, body, holder) && hit.transform.GetComponentInParent<Ragdoll>() == null)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasRoom(GameObject body, Transform holder, Vector3 spot)
        {
            foreach (Collider hit in Physics.OverlapCapsule(spot + (Vector3.up * LowestPoint), spot + (Vector3.up * HighestPoint), Radius,
                StationBounds.WithoutCeiling(~0), QueryTriggerInteraction.Ignore))
            {
                if (!IsPartOf(hit.transform, body, holder))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsPartOf(Transform found, GameObject body, Transform holder) =>
            found.IsChildOf(holder) || found.IsChildOf(body.transform);

        private static Vector3 Forward(Transform holder) => Vector3.ProjectOnPlane(holder.forward, Vector3.up).normalized;
    }
}
