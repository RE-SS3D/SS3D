using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// The flat top of something climbable, where it stands in the world: a rectangle about its middle, turned about up. Points
    /// on it are in its own plane, x along its width and y along its depth (<see cref="ClimbRules.LandingSpots"/>).
    /// </summary>
    public readonly struct ClimbSurface
    {
        /// <summary>The middle of the top, world.</summary>
        public readonly Vector3 Middle;

        /// <summary>Its turn about up.</summary>
        public readonly Quaternion Turn;

        /// <summary>Half its width and depth, metres.</summary>
        public readonly Vector2 HalfSize;

        public ClimbSurface(Vector3 middle, float yaw, Vector2 halfSize)
        {
            Middle = middle;
            Turn = Quaternion.Euler(0f, yaw, 0f);
            HalfSize = halfSize;
        }

        /// <summary>Its height, metres above the deck.</summary>
        public float Height => Middle.y;

        /// <summary>The top of an upright box.</summary>
        public static ClimbSurface Of(BoxCollider box)
        {
            Transform at = box.transform;
            Vector3 scale = at.lossyScale;
            Vector3 middle = at.TransformPoint(box.center + (Vector3.up * (box.size.y * 0.5f)));
            return new ClimbSurface(middle, at.eulerAngles.y,
                new Vector2(Mathf.Abs(box.size.x * scale.x), Mathf.Abs(box.size.z * scale.z)) * 0.5f);
        }

        public Vector2 ToPlane(Vector3 point)
        {
            Vector3 local = Quaternion.Inverse(Turn) * (point - Middle);
            return new Vector2(local.x, local.z);
        }

        /// <summary>A point of the plane, world, at the top's height.</summary>
        public Vector3 ToWorld(Vector2 point) => Middle + (Turn * new Vector3(point.x, 0f, point.y));

        /// <summary>A way in the plane, world.</summary>
        public Vector3 WayToWorld(Vector2 way) => Turn * new Vector3(way.x, 0f, way.y);

        /// <summary>Whether <paramref name="point"/> is over the top or within <paramref name="margin"/> metres of it, whatever its height.</summary>
        public bool IsOver(Vector3 point, float margin = 0f)
        {
            Vector2 local = ToPlane(point);
            return Mathf.Abs(local.x) <= HalfSize.x + margin && Mathf.Abs(local.y) <= HalfSize.y + margin;
        }

        /// <summary>Whether <paramref name="body"/> stands diagonally off a corner, so past two of its sides.</summary>
        public bool IsPastACorner(Vector3 body)
        {
            Vector2 local = ToPlane(body);
            return Mathf.Abs(local.x) > HalfSize.x && Mathf.Abs(local.y) > HalfSize.y;
        }

        /// <summary>
        /// The point of its edge nearest <paramref name="body"/>, at the top's height, and the way out from there. With
        /// <paramref name="otherSide"/>, on the other of the two sides that meet at the nearest corner.
        /// </summary>
        public Vector3 NearestEdge(Vector3 body, out Vector3 outward, bool otherSide = false)
        {
            Vector2 edge = ClimbRules.NearestEdge(ToPlane(body), HalfSize, out Vector2 way, otherSide);
            outward = WayToWorld(way);
            return ToWorld(edge);
        }
    }
}
