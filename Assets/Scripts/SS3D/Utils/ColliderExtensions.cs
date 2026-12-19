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
    }
}
