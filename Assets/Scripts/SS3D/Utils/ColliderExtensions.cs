using UnityEngine;

namespace SS3D.Utils
{
    public static class ColliderExtensions
    {
        /// <summary>
        /// The point of the collider nearest <paramref name="point"/>. <see cref="Collider.ClosestPoint"/> only supports
        /// box, sphere, capsule and convex mesh colliders: on a non-convex mesh (the dual-grid walls, much furniture) it
        /// logs an error and returns the query point, a distance of 0. Those, and any other collider type, use the nearest
        /// point of their bounds. Prefer this to calling <see cref="Collider.ClosestPoint"/> on a collider of unknown type.
        /// </summary>
        public static Vector3 NearestPoint(this Collider collider, Vector3 point) =>
            collider is BoxCollider or SphereCollider or CapsuleCollider or MeshCollider { convex: true }
                ? collider.ClosestPoint(point)
                : collider.ClosestPointOnBounds(point);

        /// <summary>
        /// The space the collider takes in its own object's coordinates. Unlike <see cref="Collider.bounds"/> it also works on a
        /// prefab and on a collider that is off. False for a non-convex mesh and any other type.
        /// </summary>
        public static bool TryGetLocalBounds(this Collider collider, out Bounds bounds)
        {
            switch (collider)
            {
                case BoxCollider box:
                    bounds = new Bounds(box.center, box.size);
                    return true;
                case SphereCollider sphere:
                    bounds = new Bounds(sphere.center, Vector3.one * (sphere.radius * 2f));
                    return true;
                case CapsuleCollider capsule:
                    Vector3 size = Vector3.one * (capsule.radius * 2f);
                    size[capsule.direction] = Mathf.Max(capsule.height, capsule.radius * 2f);
                    bounds = new Bounds(capsule.center, size);
                    return true;
                case MeshCollider mesh when mesh.convex && mesh.sharedMesh != null:
                    bounds = mesh.sharedMesh.bounds;
                    return true;
                default:
                    bounds = default;
                    return false;
            }
        }
    }
}
