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
        {
            IStandsOnGround stands = body != null ? body.GetComponentInParent<IStandsOnGround>() : null;
            _ground = stands?.Ground;
            _position = _ground != null ? Quaternion.Inverse(_ground.rotation) * (world - _ground.position) : world;
        }

        /// <summary>Whether it can move at all.</summary>
        public bool Moves => _ground != null;

        /// <summary>Where it is in the world now.</summary>
        public Vector3 World => _ground != null ? _ground.position + (_ground.rotation * _position) : _position;
    }
}
