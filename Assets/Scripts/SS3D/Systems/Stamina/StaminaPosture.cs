using UnityEngine;

namespace SS3D.Systems.Stamina
{
    /// <summary>
    /// Posture scales stamina regen (stamina.md §2; health parity plan decision 30): Downed regains fastest, a body
    /// standing still faster than one moving. A timed combat knockdown gets no bonus, so the taser follow-up window holds.
    /// </summary>
    public static class StaminaPosture
    {
        public const float DownedRegenScale = 1.75f;
        public const float StillRegenScale = 1.25f;

        /// <summary>Planar speed below which a body counts as standing still.</summary>
        public const float StillSpeedThreshold = 0.1f;

        /// <summary>Seconds of observed movement each stillness reading covers.</summary>
        public const float StillnessWindow = 0.5f;

        public static float RegenScale(bool downed, bool timedKnockdown, bool still)
        {
            if (timedKnockdown)
            {
                return 1f;
            }

            if (downed)
            {
                return DownedRegenScale;
            }

            return still ? StillRegenScale : 1f;
        }
    }

    /// <summary>
    /// Server-side stillness from the planar path the body's transform travels over <see cref="StaminaPosture.StillnessWindow"/>.
    /// It reads the server's transform, never a client-reported velocity (plan decision 31). A body starts as moving
    /// until its first full window.
    /// </summary>
    public sealed class StillnessTracker
    {
        private Vector2 _last;
        private float _path;
        private float _elapsed;
        private bool _hasSample;

        public bool IsStill { get; private set; }

        public void Sample(Vector3 position, float deltaTime)
        {
            Vector2 planar = new(position.x, position.z);
            if (!_hasSample)
            {
                _last = planar;
                _hasSample = true;
                return;
            }

            _path += Vector2.Distance(planar, _last);
            _last = planar;
            _elapsed += Mathf.Max(deltaTime, 0f);
            if (_elapsed < StaminaPosture.StillnessWindow)
            {
                return;
            }

            IsStill = _path / _elapsed < StaminaPosture.StillSpeedThreshold;
            _path = 0f;
            _elapsed = 0f;
        }
    }
}
