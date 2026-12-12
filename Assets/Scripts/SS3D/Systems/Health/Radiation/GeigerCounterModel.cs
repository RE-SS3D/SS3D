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

        /// <summary>
        /// Clicks a second for a reading. /tg/ plays a busier 0.2 s sample per level; SS3D clicks faster instead.
        /// </summary>
        public static float ClicksPerSecond(RadiationDanger danger) => danger switch
        {
            RadiationDanger.Low => 2f,
            RadiationDanger.Medium => 5f,
            RadiationDanger.High => 10f,
            RadiationDanger.Extreme => 20f,
            _ => 0f,
        };
    }
}
