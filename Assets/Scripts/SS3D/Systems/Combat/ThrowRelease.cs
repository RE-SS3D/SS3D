using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>Where a thrown item leaves the hand (<see cref="CombatInteractionNetwork"/>).</summary>
    internal static class ThrowRelease
    {
        private const float ClearanceRadius = 0.08f;

        /// <summary>Pulls the release point back toward the chest when a wall stands in front of <paramref name="thrower"/>.</summary>
        public static Vector3 Clear(Transform thrower, int mask, Vector3 feet, Vector3 release)
        {
            Vector3 chest = new(feet.x, release.y, feet.z);
            Vector3 toRelease = release - chest;
            float distance = toRelease.magnitude;
            if (distance < 0.001f)
            {
                return release;
            }

            Vector3 direction = toRelease / distance;
            float clear = distance;
            foreach (RaycastHit hit in Physics.SphereCastAll(chest, ClearanceRadius, direction, distance, mask, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform != null && !hit.transform.IsChildOf(thrower) && hit.distance < clear)
                {
                    clear = Mathf.Max(0f, hit.distance - 0.01f);
                }
            }

            return chest + (direction * clear);
        }
    }
}
