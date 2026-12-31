using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Interactions
{
    /// <summary>
    /// A place in the world kept relative to the moving ground a body stood on when it was taken (<see cref="IStandsOnGround"/>),
    /// and to the body where something pushes that about (<see cref="IPushedAbout"/>).
    /// </summary>
    public readonly struct GroundedPoint
    {
        private readonly Transform _ground;
        private readonly Vector3 _position;
        private readonly GameObject _body;
        private readonly Vector3 _pushed;

        /// <param name="body">The body, or anything it holds or wears; null for a place that doesn't move.</param>
        public GroundedPoint(GameObject body, Vector3 world)
            : this(GroundOf(body), world)
        {
            _body = body;
            _pushed = PushedOf(body);
        }

        /// <param name="ground">What the place is on; null for a place that doesn't move.</param>
        public GroundedPoint(Transform ground, Vector3 world)
        {
            _ground = ground;
            _position = _ground != null ? Quaternion.Inverse(_ground.rotation) * (world - _ground.position) : world;
            _body = null;
            _pushed = Vector3.zero;
        }

        /// <summary>Whether it can move at all.</summary>
        public bool Moves => _ground != null;

        /// <summary>Where it is in the world now.</summary>
        public Vector3 World
        {
            get
            {
                // Asked each time: what counts the pushes may only be put on the body by the first of them.
                Vector3 position = _position + PushedOf(_body) - _pushed;
                return _ground != null ? _ground.position + (_ground.rotation * position) : position;
            }
        }

        /// <summary>The moving ground <paramref name="body"/> stands on, or null.</summary>
        public static Transform GroundOf(GameObject body) =>
            body != null ? body.GetComponentInParent<IStandsOnGround>()?.Ground : null;

        private static Vector3 PushedOf(GameObject body) =>
            body != null ? body.GetComponentInParent<IPushedAbout>()?.Pushed ?? Vector3.zero : Vector3.zero;
    }
}
