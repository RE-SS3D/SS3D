namespace SS3D.Systems.Health
{
    /// <summary>
    /// What a geiger counter shows (/tg/ <c>geiger_counter.dm</c>): the danger of the last pulse that reached it,
    /// cleared after <see cref="ResetSeconds"/> without one (<c>TIME_WITHOUT_RADIATION_BEFORE_RESET</c>).
    /// </summary>
    public sealed class GeigerCounterModel
    {
        public const float ResetSeconds = 5f;

        private float _lastPulse = float.NegativeInfinity;
        private RadiationDanger _danger;

        /// <summary>A pulse reached the counter at <paramref name="now"/> (s).</summary>
        public void Sense(RadiationDanger danger, float now)
        {
            _danger = danger;
            _lastPulse = now;
        }

        /// <summary>The reading at <paramref name="now"/>: None once 5 s passed without a pulse.</summary>
        public RadiationDanger Reading(float now) => now - _lastPulse >= ResetSeconds ? RadiationDanger.None : _danger;

        /// <summary>Samples per reading in /tg/'s <c>looping_sound/geiger</c>: low, med, high, ext.</summary>
        public const int SamplesPerLevel = 4;

        /// <summary>
        /// Index of the first of the reading's <see cref="SamplesPerLevel"/> samples, or -1 for silence.
        /// /tg/ plays one random sample of the reading's set after another.
        /// </summary>
        public static int FirstSample(RadiationDanger danger) =>
            danger is >= RadiationDanger.Low and <= RadiationDanger.Extreme ? ((int)danger - (int)RadiationDanger.Low) * SamplesPerLevel : -1;
    }
}
