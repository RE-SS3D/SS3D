using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Selection
{
    /// <summary>
    /// Resolves world-space interaction points for a shader-picked selectable.
    /// </summary>
    public static class SelectionTargetUtility
    {
        /// <summary>
        /// Casts a camera ray against colliders on the selectable and its non-selectable
        /// descendants, producing a point and normal for interaction range checks.
        /// </summary>
        public static bool TryResolveInteractionPoint(Camera camera, Selectable selectable, out Vector3 point, out Vector3 normal)
        {
            point = Vector3.zero;
            normal = Vector3.zero;

            if (camera == null || selectable == null)
            {
                return false;
            }

            Vector2 screenPosition = Mouse.current != null
                ? Mouse.current.position.ReadValue()
                : new Vector2(camera.pixelWidth * 0.5f, camera.pixelHeight * 0.5f);

            Ray ray = camera.ScreenPointToRay(screenPosition);
            return TryResolveInteractionPoint(ray, selectable, out point, out normal);
        }

        /// <summary>
        /// Casts a ray against colliders on the selectable and its non-selectable
        /// descendants, producing a point and normal for interaction range checks.
        /// </summary>
        public static bool TryResolveInteractionPoint(Ray ray, Selectable selectable, out Vector3 point, out Vector3 normal)
        {
            point = Vector3.zero;
            normal = Vector3.zero;

            if (selectable == null)
            {
                return false;
            }

            List<Collider> colliders = new();
            CollectColliders(selectable.gameObject, selectable, colliders);

            if (colliders.Count == 0)
            {
                return TryResolveOnLook(ray, selectable, out point, out normal);
            }

            if (TryRaycastColliders(ray, colliders, out point, out normal))
            {
                return true;
            }

            float closestDistanceSqr = float.PositiveInfinity;
            Vector3 closestPoint = Vector3.zero;
            bool foundClosest = false;

            foreach (Collider collider in colliders)
            {
                Vector3 candidate = GetClosestPoint(collider, ray.origin);
                float distanceSqr = (candidate - ray.origin).sqrMagnitude;
                if (distanceSqr >= closestDistanceSqr)
                {
                    continue;
                }

                closestDistanceSqr = distanceSqr;
                closestPoint = candidate;
                foundClosest = true;
            }

            if (!foundClosest)
            {
                return false;
            }

            point = closestPoint;
            normal = (closestPoint - ray.origin).sqrMagnitude > 0.001f
                ? (closestPoint - ray.origin).normalized
                : Vector3.up;

            return true;
        }

        /// <summary>
        /// The point on what the selectable shows, for one whose colliders are all off: an item lying in an open locker.
        /// </summary>
        private static bool TryResolveOnLook(Ray ray, Selectable selectable, out Vector3 point, out Vector3 normal)
        {
            point = Vector3.zero;
            normal = Vector3.up;
            bool any = false;
            Bounds look = default;
            foreach (Renderer renderer in selectable.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || renderer.forceRenderingOff || renderer is ParticleSystemRenderer
                    || renderer.GetComponentInParent<Selectable>() != selectable)
                {
                    continue;
                }

                if (any)
                {
                    look.Encapsulate(renderer.bounds);
                }
                else
                {
                    look = renderer.bounds;
                    any = true;
                }
            }

            if (any)
            {
                point = look.IntersectRay(ray, out float distance) ? ray.GetPoint(distance) : look.center;
            }

            return any;
        }

        /// <summary>
        /// Where the ray meets the selectable's own colliders (not those of nested selectables), with no closest-point
        /// fallback: false when the ray misses them. Aim needs this; a range check can use
        /// <see cref="TryResolveInteractionPoint(Ray, Selectable, out Vector3, out Vector3)"/>.
        /// </summary>
        public static bool TryRaycastSelectable(Ray ray, Selectable selectable, out Vector3 point, out Vector3 normal)
        {
            point = Vector3.zero;
            normal = Vector3.zero;
            if (selectable == null)
            {
                return false;
            }

            List<Collider> colliders = new();
            CollectColliders(selectable.gameObject, selectable, colliders);
            return TryRaycastColliders(ray, colliders, out point, out normal);
        }

        private static bool TryRaycastColliders(Ray ray, List<Collider> colliders, out Vector3 point, out Vector3 normal)
        {
            point = Vector3.zero;
            normal = Vector3.zero;
            float closestDistance = float.PositiveInfinity;
            bool foundHit = false;
            foreach (Collider collider in colliders)
            {
                if (!collider.Raycast(ray, out RaycastHit hit, float.PositiveInfinity) || hit.distance >= closestDistance)
                {
                    continue;
                }

                closestDistance = hit.distance;
                point = hit.point;
                normal = hit.normal;
                foundHit = true;
            }

            return foundHit;
        }

        /// <summary>
        /// <see cref="Collider.ClosestPoint"/> only supports box/sphere/capsule and convex meshes.
        /// Non-convex MeshColliders (common on furniture) must use bounds instead or Unity logs every frame.
        /// </summary>
        private static Vector3 GetClosestPoint(Collider collider, Vector3 position)
        {
            if (collider is MeshCollider { convex: false })
            {
                return collider.ClosestPointOnBounds(position);
            }

            if (collider is BoxCollider or SphereCollider or CapsuleCollider or MeshCollider)
            {
                return collider.ClosestPoint(position);
            }

            return collider.ClosestPointOnBounds(position);
        }

        private static void CollectColliders(GameObject gameObject, Selectable root, List<Collider> colliders)
        {
            Selectable current = gameObject.GetComponent<Selectable>();
            if (current != null && current != root)
            {
                return;
            }

            Collider collider = gameObject.GetComponent<Collider>();
            if (collider != null && collider.enabled)
            {
                colliders.Add(collider);
            }

            foreach (Transform child in gameObject.transform)
            {
                CollectColliders(child.gameObject, root, colliders);
            }
        }
    }
}
