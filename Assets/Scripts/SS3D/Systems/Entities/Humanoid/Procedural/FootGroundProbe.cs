using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// What a foot stands on: the first surface under a planned foot spot, no more than a step above the body's floor. Tables,
    /// chair seats and low machines are taller than a step, so a foot beside them stays on the floor instead of climbing on.
    /// </summary>
    public static class FootGroundProbe
    {
        /// <summary>How far below the body's floor the probe still finds ground (a kerb, a drop), metres.</summary>
        public const float DropReach = 0.9f;

        /// <summary>
        /// The ground under <paramref name="point"/>, probed from <paramref name="stepUp"/> above <paramref name="floorHeight"/>
        /// (the body's floor). The ray starts inside anything taller than a step, and a ray does not hit the inside of a
        /// collider, so that surface is skipped. False, with the point as it was, when nothing is there.
        /// </summary>
        public static bool Probe(Vector3 point, float floorHeight, float stepUp, int mask, out Vector3 groundPoint, out Vector3 groundNormal)
        {
            Vector3 origin = new(point.x, floorHeight + stepUp, point.z);
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, stepUp + DropReach, mask, QueryTriggerInteraction.Ignore))
            {
                groundPoint = hit.point;
                groundNormal = hit.normal;
                return true;
            }

            groundPoint = point;
            groundNormal = Vector3.up;
            return false;
        }
    }
}
