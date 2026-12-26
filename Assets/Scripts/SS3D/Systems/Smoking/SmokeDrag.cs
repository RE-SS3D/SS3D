using UnityEngine;

namespace SS3D.Systems.Smoking
{
    /// <summary>
    /// One smoker's pull on a smoke, on the server: it goes on as long as it is asked for again in time, up to
    /// <see cref="MaxSeconds"/>, and ends in one breath out, bigger the longer it was. Pure, so EditMode tests it
    /// (<c>SmokeDragTests</c>).
    /// </summary>
    public sealed class SmokeDrag
    {
        /// <summary>The longest pull: lungs are full then.</summary>
        public const float MaxSeconds = 4.5f;

        /// <summary>Seconds from the smoke leaving the lips to the breath out, while the hand comes down.</summary>
        public const float BreathSeconds = 0.35f;

        private float _started;
        private float _until;
        private float _exhaleAt = float.PositiveInfinity;
        private float _length;

        /// <summary>The smoke is being pulled on.</summary>
        public bool IsPulling { get; private set; }

        /// <summary>The pull is over and its breath is still in.</summary>
        public bool HoldsBreath => _exhaleAt < float.PositiveInfinity;

        /// <summary>Pulls until <paramref name="seconds"/> from <paramref name="now"/>, starting or going on. Not with the breath held.</summary>
        public void Pull(float now, float seconds)
        {
            if (HoldsBreath)
            {
                return;
            }

            if (!IsPulling)
            {
                IsPulling = true;
                _started = now;
                _until = now;
            }

            _until = Mathf.Min(Mathf.Max(_until, now + seconds), _started + MaxSeconds);
        }

        /// <summary>The smoke left the lips (dropped, put out): the pull ends here.</summary>
        public void Stop(float now) => _until = Mathf.Min(_until, now);

        /// <summary>The smoke went out: the pull is over with nothing to breathe out, and one lit again starts anew.</summary>
        public void Reset()
        {
            IsPulling = false;
            _exhaleAt = float.PositiveInfinity;
            _length = 0f;
        }

        /// <summary>
        /// Runs the pull; true when the breath goes out now, with its <paramref name="strength"/>: 0 for a short puff, 1 for full
        /// lungs.
        /// </summary>
        public bool Tick(float now, out float strength)
        {
            if (IsPulling && now >= _until)
            {
                IsPulling = false;
                _length = _until - _started;
                _exhaleAt = _until + BreathSeconds;
            }

            strength = Mathf.InverseLerp(0.5f, MaxSeconds, _length);
            if (now < _exhaleAt)
            {
                return false;
            }

            _exhaleAt = float.PositiveInfinity;
            return true;
        }
    }
}
