using SS3D.Systems.Entities.Humanoid.Driving;
using UnityEngine;

namespace SS3D.Systems.Vehicles
{
    /// <summary>
    /// Server: a vehicle let go of beside a wall is moved out of it, once, before its boxes turn solid. While driven only its
    /// circle and corners are kept clear, and a box left standing in a wall could only be dragged out or along it
    /// (<c>DragRules.OverlapStopsMove</c>).
    /// </summary>
    public static class VehicleParking
    {
        /// <summary>The most it is moved, metres.</summary>
        public const float MaxNudge = 0.25f;

        private const float Skin = 0.01f;

        /// <summary>How far to move something pushed out by <paramref name="nudge"/> and now by <paramref name="more"/>, along the floor and at most <see cref="MaxNudge"/>.</summary>
        public static Vector3 Add(Vector3 nudge, Vector3 more)
        {
            Vector3 sum = nudge + more;
            sum.y = 0f;
            return Vector3.ClampMagnitude(sum, MaxNudge);
        }

        public static void ServerClear(Transform vehicle, Collider[] solids)
        {
            Physics.SyncTransforms();
            int mask = VehicleRoom.FixedMask();
            Vector3 nudge = Vector3.zero;
            foreach (Collider solid in solids)
            {
                if (solid == null || !solid.enabled)
                {
                    continue;
                }

                Bounds bounds = solid.bounds;
                foreach (Collider hit in Physics.OverlapBox(bounds.center + nudge, bounds.extents, Quaternion.identity, mask, QueryTriggerInteraction.Ignore))
                {
                    // Only what pushes it sideways: the floor under its wheels pushes it up.
                    if (VehicleRoom.IsFixed(hit, vehicle)
                        && Physics.ComputePenetration(solid, solid.transform.position + nudge, solid.transform.rotation,
                            hit, hit.transform.position, hit.transform.rotation, out Vector3 away, out float depth)
                        && Mathf.Abs(away.y) < 0.5f)
                    {
                        nudge = Add(nudge, away * (depth + Skin));
                    }
                }
            }

            if (nudge != Vector3.zero)
            {
                vehicle.position += nudge;
                Physics.SyncTransforms();
            }
        }
    }
}
