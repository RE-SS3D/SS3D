using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Interactions
{
    /// <summary>A place in the world kept relative to the moving ground a body stood on when it was taken (<see cref="IStandsOnGround"/>).</summary>
    public readonly struct GroundedPoint
    {
        private readonly Transform _ground;
        private readonly Vector3 _position;

        /// <param name="body">The body, or anything it holds or wears; null for a place that doesn't move.</param>
        public GroundedPoint(GameObject body, Vector3 world)
            : this(GroundOf(body), world)
        {
        }

        /// <param name="ground">What the place is on; null for a place that doesn't move.</param>
        public GroundedPoint(Transform ground, Vector3 world)
        {
            _ground = ground;
            _position = _ground != null ? Quaternion.Inverse(_ground.rotation) * (world - _ground.position) : world;
        }

        /// <summary>Whether it can move at all.</summary>
        public bool Moves => _ground != null;

        /// <summary>Where it is in the world now.</summary>
        public Vector3 World => _ground != null ? _ground.position + (_ground.rotation * _position) : _position;

        /// <summary>The moving ground <paramref name="body"/> stands on, or null.</summary>
        public static Transform GroundOf(GameObject body) =>
            body != null ? body.GetComponentInParent<IStandsOnGround>()?.Ground : null;
    }
}
