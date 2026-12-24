using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// A value that follows its source exactly until the source jumps in a single frame, then crosses over from what it last
    /// showed. It never leaves the range between the two, so a jump part way through a crossing stays smooth too.
    /// </summary>
    internal struct JumpFade
    {
        private float _shown;
        private float _from;
        private float _elapsed;
        private bool _hasShown;
        private bool _fading;

        /// <summary>
        /// This frame's value for the source's <paramref name="live"/> one; <paramref name="jumped"/> when the source is not going
        /// on from last frame's, which starts a crossing of <paramref name="seconds"/>.
        /// </summary>
        public float Step(float live, bool jumped, float seconds, float dt)
        {
            if (jumped && _hasShown)
            {
                _from = _shown;
                _elapsed = 0f;
                _fading = true;
            }

            _hasShown = true;
            if (!_fading)
            {
                _shown = live;
                return live;
            }

            _elapsed += dt;
            float share = ProceduralMath.SmoothStep(0f, seconds, _elapsed);
            _fading = share < 1f;
            _shown = Mathf.Lerp(_from, live, share);
            return _shown;
        }

        /// <summary>Nothing has been shown yet: the next value is taken as it is.</summary>
        public void Reset() => this = default;
    }
}
