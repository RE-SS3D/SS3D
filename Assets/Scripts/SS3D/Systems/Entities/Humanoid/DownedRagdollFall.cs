using System;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// How a standing body goes Downed (the owner, 2026-12-08: "can we try ragdolling into downed instead"): on the server,
    /// <see cref="Ragdoll"/> presents it Collapsed, so it falls as a ragdoll, and lays it down Downed once the ragdoll settles.
    /// That change blends every peer's bones from the ragdoll into lying, as a knockdown that runs out on a Downed body does,
    /// so it needs nothing new on the wire. Off, the body plays the captured falls (<see cref="Body.DownedAnimation"/>). A body
    /// already on the floor, or mid get-up, goes Downed as before.
    /// </summary>
    [Serializable]
    public sealed class DownedRagdollFall
    {
        [Tooltip("A standing body that goes Downed falls as a ragdoll, then blends into lying once it settles. Off plays the captured fall clips.")]
        [SerializeField]
        private bool _enabled = true;

        [Tooltip("Shortest ragdoll fall before the body lies down Downed, seconds.")]
        [SerializeField]
        private float _minSeconds = 0.6f;

        [Tooltip("Longest ragdoll fall, seconds: a body that does not settle (sliding, floating) lies down then.")]
        [SerializeField]
        private float _maxSeconds = 2.5f;

        [Tooltip("The fall has settled once the hips move slower than this, metres a second.")]
        [SerializeField]
        private float _settleSpeed = 0.3f;

        private bool _falling;
        private float _seconds;
        private Rigidbody _hipsBody;

        public DownedRagdollFall()
        {
        }

        internal DownedRagdollFall(bool enabled, float minSeconds, float maxSeconds, float settleSpeed)
        {
            _enabled = enabled;
            _minSeconds = minSeconds;
            _maxSeconds = maxSeconds;
            _settleSpeed = settleSpeed;
        }

        /// <summary>Server: a standing body is ragdolling on its way to Downed.</summary>
        public bool Falling => _falling;

        /// <summary>
        /// Server: what a presentation write of <paramref name="state"/> becomes. Downed for a <paramref name="standing"/> body
        /// starts the ragdoll fall (Collapsed, untimed); Downed during the fall changes nothing (false: skip the write, the fall
        /// lies down Downed when it settles); any other state ends the fall.
        /// </summary>
        public bool Redirect(ref BodyPresentationState state, bool standing)
        {
            if (state != BodyPresentationState.Downed)
            {
                _falling = false;
                return true;
            }

            if (_falling)
            {
                return false;
            }

            if (_enabled && standing)
            {
                _falling = true;
                _seconds = 0f;
                state = BodyPresentationState.Collapsed;
            }

            return true;
        }

        /// <summary>Server, each frame of the ragdoll: true once the fall has settled, when the body should lie down Downed.</summary>
        public bool Settle(Transform hips, float dt)
        {
            if (_falling && _hipsBody == null && hips != null)
            {
                hips.TryGetComponent(out _hipsBody);
            }

            return Settle(_hipsBody != null ? _hipsBody.linearVelocity.magnitude : 0f, dt);
        }

        /// <summary>
        /// As <see cref="Settle(Transform, float)"/>, with the hips' speed: not before <c>_minSeconds</c>, then once they are
        /// slower than <c>_settleSpeed</c>, and at <c>_maxSeconds</c> regardless.
        /// </summary>
        internal bool Settle(float hipsSpeed, float dt)
        {
            if (!_falling)
            {
                return false;
            }

            _seconds += dt;
            if (_seconds < _minSeconds || (hipsSpeed >= _settleSpeed && _seconds < _maxSeconds))
            {
                return false;
            }

            _falling = false;
            return true;
        }
    }
}
