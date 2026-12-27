using UnityEngine;

namespace SS3D.Systems.Shuttles
{
    /// <summary>
    /// Where a moving grid is and how it moves at one instant (Documents/plans/shuttle-grids.plan.md, Phase 1). A grid turns
    /// only about the vertical, so its heading is a yaw. Everything aboard is kept and sent relative to this, so a grid that
    /// moves costs one frame a tick however much it carries. The default value is the world: at the origin, at rest.
    /// </summary>
    public readonly struct GridFrame
    {
        /// <summary>Faster than this between two poses is a jump (m/s): it is at the one, then at the other, and never moved.</summary>
        public const float JumpSpeed = 60f;

        public readonly Vector3 Position;

        /// <summary>Heading, degrees.</summary>
        public readonly float Yaw;

        /// <summary>World velocity of the origin, m/s.</summary>
        public readonly Vector3 Velocity;

        /// <summary>Degrees per second.</summary>
        public readonly float YawRate;

        public GridFrame(Vector3 position, float yaw, Vector3 velocity = default, float yawRate = 0f)
        {
            Position = position;
            Yaw = yaw;
            Velocity = velocity;
            YawRate = yawRate;
        }

        public Quaternion Rotation => Quaternion.Euler(0f, Yaw, 0f);

        /// <summary>The turn as a vector, radians per second.</summary>
        private Vector3 Spin => new(0f, YawRate * Mathf.Deg2Rad, 0f);

        public bool Moves => Velocity != Vector3.zero || YawRate != 0f;

        public Vector3 PointToWorld(Vector3 local) => Position + (Rotation * local);

        public Vector3 PointToLocal(Vector3 world) => Quaternion.Inverse(Rotation) * (world - Position);

        public Vector3 DirectionToWorld(Vector3 local) => Rotation * local;

        public Vector3 DirectionToLocal(Vector3 world) => Quaternion.Inverse(Rotation) * world;

        public Quaternion RotationToWorld(Quaternion local) => Rotation * local;

        public Quaternion RotationToLocal(Quaternion world) => Quaternion.Inverse(Rotation) * world;

        /// <summary>The world velocity of the spot of this grid now at <paramref name="world"/>.</summary>
        public Vector3 VelocityAt(Vector3 world) => Velocity + Vector3.Cross(Spin, world - Position);

        /// <summary>
        /// How something drifting free beside the grid speeds up as seen from it, m/s² on world axes: the Coriolis and
        /// centrifugal terms of a turning frame. <paramref name="relativeVelocity"/> is its velocity against the grid. A grid
        /// that speeds up is not in it.
        /// </summary>
        public Vector3 DriftAcceleration(Vector3 world, Vector3 relativeVelocity)
        {
            Vector3 spin = Spin;
            return (-2f * Vector3.Cross(spin, relativeVelocity)) - Vector3.Cross(spin, Vector3.Cross(spin, world - Position));
        }

        /// <summary>
        /// The frame <paramref name="t"/> of the way between two <paramref name="seconds"/> apart, the shorter way round, with
        /// the velocities that take it there. Past 1 it goes on as it went.
        /// </summary>
        public static GridFrame Between(in GridFrame from, in GridFrame to, float t, float seconds)
        {
            if ((to.Position - from.Position).magnitude > JumpSpeed * seconds)
            {
                GridFrame there = t < 1f ? from : to;
                return new GridFrame(there.Position, there.Yaw);
            }

            float turn = Mathf.DeltaAngle(from.Yaw, to.Yaw);
            float rate = seconds > 0f ? 1f / seconds : 0f;
            return new GridFrame(Vector3.LerpUnclamped(from.Position, to.Position, t), from.Yaw + (turn * t),
                (to.Position - from.Position) * rate, turn * rate);
        }
    }

    /// <summary>The rigid move that takes a grid from one shown pose to the next: what everything aboard is carried by.</summary>
    public readonly struct GridShift
    {
        private readonly Vector3 _from;
        private readonly Vector3 _to;

        public GridShift(in GridFrame from, in GridFrame to)
        {
            _from = from.Position;
            _to = to.Position;
            Degrees = Mathf.DeltaAngle(from.Yaw, to.Yaw);
            Turn = Quaternion.Euler(0f, Degrees, 0f);
        }

        public Quaternion Turn { get; }

        /// <summary>The turn about the vertical: what a heading kept in the world changes by.</summary>
        public float Degrees { get; }

        public Vector3 Point(Vector3 world) => _to + (Turn * (world - _from));

        public Vector3 Direction(Vector3 world) => Turn * world;

        public Quaternion Rotation(Quaternion world) => Turn * world;
    }
}
