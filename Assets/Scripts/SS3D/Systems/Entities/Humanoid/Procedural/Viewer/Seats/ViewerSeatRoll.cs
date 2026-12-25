using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Objects mode's Roll preview (Documents/plans/sitting.plan.md): drives the seat round a ten-second loop of the moves the
    /// flop shows best, so it can be tuned live against the settings asset. It runs the game's seat rules
    /// (<see cref="SeatRules.Spin"/>, the spray's glide), not a recording: a roll forward and a hard stop, a flick that spins the
    /// seat round on its inertia, a roll back home that turns it to face the way, and two sprays' glide. A seat that doesn't
    /// roll only spins, and one that holds still (a booth) does neither: its sitter's flop shows alone.
    /// </summary>
    internal sealed class ViewerSeatRoll
    {
        /// <summary>The preview's rolling speed, m/s, and how quickly it gets there and stops, m/s².</summary>
        private const float RollSpeed = 1.4f;
        private const float RollAcceleration = 9f;
        private const float LoopSeconds = 10f;
        /// <summary>Close enough to the start to stop rolling home, metres.</summary>
        private const float HomeDistance = 0.05f;

        private float _time;
        private Vector3 _offset;
        private Vector3 _velocity;
        private Vector3 _glide;
        private float _yaw;
        private float _spin;
        private bool _sprayed;

        /// <summary>From the start: at home, facing the way the body faced.</summary>
        public void Reset()
        {
            _time = 0f;
            _offset = _velocity = _glide = Vector3.zero;
            _yaw = _spin = 0f;
            _sprayed = false;
        }

        /// <summary>
        /// Steps the loop <paramref name="dt"/> seconds. <paramref name="offset"/> is the seat's place from home (in the axes the
        /// body faced at the start), <paramref name="yaw"/> its turn from there, degrees.
        /// </summary>
        public void Step(float dt, bool rolls, bool spins, out Vector3 offset, out float yaw)
        {
            _time = Mathf.Repeat(_time + dt, LoopSeconds);
            Vector3 home = -_offset;
            home.y = 0f;
            Vector3 keys = _time switch
            {
                < 1.2f => Vector3.forward,
                >= 4.5f and < 6.5f when home.magnitude > HomeDistance => home.normalized,
                >= 9f when home.magnitude > HomeDistance => home.normalized,
                _ => Vector3.zero,
            };
            if (!rolls && _time >= 1.2f)
            {
                keys = Vector3.zero;
            }

            // The flick: the key for straight behind held a moment, then let go, so the seat coasts round.
            bool flick = _time is >= 2.2f and < 2.45f;
            bool held = flick || keys != Vector3.zero;
            float heldYaw = flick ? _yaw + 180f : keys != Vector3.zero ? Quaternion.LookRotation(keys).eulerAngles.y : _yaw;
            if (rolls || spins)
            {
                _yaw = SeatRules.Spin(_yaw, ref _spin, held, heldYaw, dt);
            }

            if (rolls)
            {
                if (_time >= 6.5f && !_sprayed)
                {
                    // Two sprays at the way it faces push it back, as a fire extinguisher does.
                    _glide += Quaternion.Euler(0f, _yaw, 0f) * Vector3.back * Mathf.Min(2f * SeatRules.SprayPush, SeatRules.MaxGlide);
                    _sprayed = true;
                }

                _velocity = Vector3.MoveTowards(_velocity, keys * RollSpeed, RollAcceleration * dt);
                _offset += (_velocity + _glide) * dt;
                _glide *= Mathf.Exp(-SeatRules.GlideDecayRate * dt);
            }

            if (_time < 6.5f)
            {
                _sprayed = false;
            }

            offset = _offset;
            yaw = _yaw;
        }
    }
}
