using UnityEngine;

namespace SS3D.Systems.Audio
{
    /// <summary>
    /// A breathing loop that has played for a while fades back, the way you stop noticing your own breath (2026-12-06
    /// playtest: a 4 s loop played for minutes). A clear rise in intensity, such as exertion turning into gasping, brings it
    /// back to full, so a body getting steadily worse keeps being heard; silence resets it. Pure, so EditMode tests it (<c>BreathingHabituationTests</c>).
    /// </summary>
    public struct BreathingHabituation
    {
        /// <summary>Seconds a loop plays at full volume before it starts fading back.</summary>
        public const float OnsetSeconds = 12f;

        /// <summary>Seconds the fade takes, from full to <see cref="HabituatedScale"/>.</summary>
        public const float FadeSeconds = 12f;

        /// <summary>Volume scale once fully faded back.</summary>
        public const float HabituatedScale = 0.35f;

        /// <summary>A rise in intensity this far above the level the loop started (or last renewed) at renews it to full.</summary>
        public const float RenewRise = 0.2f;

        private float _audibleSeconds;
        private float _anchor;

        /// <summary>Steps the loop's time at <paramref name="target"/> intensity and returns the volume scale to apply (0..1).</summary>
        public float Step(float target, float deltaTime)
        {
            if (target <= 0f)
            {
                _audibleSeconds = 0f;
                _anchor = 0f;
                return 1f;
            }

            if (_audibleSeconds <= 0f || target > _anchor + RenewRise)
            {
                _audibleSeconds = 0f;
                _anchor = target;
            }

            _audibleSeconds += Mathf.Max(deltaTime, 0f);
            float fade = Mathf.Clamp01((_audibleSeconds - OnsetSeconds) / FadeSeconds);
            return Mathf.Lerp(1f, HabituatedScale, fade);
        }
    }
}
