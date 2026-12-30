using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// The way a body may aim now (<see cref="AimArc"/>), about where it sits: every peer poses the gun within it and the server
    /// fires within it, so a shot goes where the gun points. The default limits nothing.
    /// </summary>
    public readonly struct AimLimit
    {
        /// <summary>A point nearer the pivot than this, metres along the floor, has no direction to limit.</summary>
        private const float LeastDistance = 0.01f;

        private readonly Vector3 _pivot;
        private readonly float _facing;
        private readonly float _left;
        private readonly float _right;

        public AimLimit(Vector3 pivot, float facing, float left, float right, float torso)
        {
            _pivot = pivot;
            _facing = facing;
            _left = left;
            _right = right;
            Torso = torso;
            Limits = true;
        }

        /// <summary>False for a body that aims all round.</summary>
        public bool Limits { get; }

        /// <summary>How far the torso turns for this aim, degrees; 0 leaves it at the body's own limit.</summary>
        public float Torso { get; }

        /// <summary><paramref name="point"/>, swung about the pivot to the nearer edge when it lies outside.</summary>
        public Vector3 Clamp(Vector3 point)
        {
            if (!Limits)
            {
                return point;
            }

            Read(point, out float yaw, out float distance);
            return distance < LeastDistance || (yaw >= -_left && yaw <= _right) ? point : At(Mathf.Clamp(yaw, -_left, _right), distance, point.y);
        }

        /// <summary>
        /// From <paramref name="from"/> <paramref name="share"/> of the way to <paramref name="to"/>, by no more than
        /// <paramref name="maxTurn"/> degrees: round the front, never through the back, where the arm can't follow.
        /// </summary>
        public Vector3 Ease(Vector3 from, Vector3 to, float share, float maxTurn)
        {
            Read(Clamp(from), out float yaw, out float distance);
            Read(Clamp(to), out float yawTo, out float distanceTo);
            float turn = Mathf.Clamp((yawTo - yaw) * share, -maxTurn, maxTurn);
            return At(yaw + turn, Mathf.Lerp(distance, distanceTo, share), Mathf.Lerp(from.y, to.y, share));
        }

        private void Read(Vector3 point, out float yaw, out float distance)
        {
            float x = point.x - _pivot.x;
            float z = point.z - _pivot.z;
            distance = Mathf.Sqrt((x * x) + (z * z));
            yaw = distance < LeastDistance ? 0f : Mathf.DeltaAngle(_facing, Mathf.Atan2(x, z) * Mathf.Rad2Deg);
        }

        private Vector3 At(float yaw, float distance, float height)
        {
            Vector3 way = Quaternion.Euler(0f, _facing + yaw, 0f) * Vector3.forward;
            return new Vector3(_pivot.x + (way.x * distance), height, _pivot.z + (way.z * distance));
        }
    }
}
