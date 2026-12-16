namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// How much heat one heat-exchange segment moves, after /tg/'s <c>he_pipes.dm</c> and
    /// <c>datum_pipeline.dm temperature_interact</c>: the segment's share of its network's heat
    /// capacity conducts with what is around it, at a window-like coefficient. Space is a cold
    /// sink of fixed capacity that never warms.
    /// </summary>
    public static class AtmosPipeHeatExchange
    {
        /// <summary>/tg/'s <c>WINDOW_HEAT_TRANSFER_COEFFICIENT</c>, per /tg/ atmos tick.</summary>
        public const float ConductionCoefficient = 0.1f;

        /// <summary>Length of a /tg/ atmos tick (s), which <see cref="ConductionCoefficient"/> is per.</summary>
        public const float ReferenceTickSeconds = 0.5f;

        /// <summary>Differences smaller than this (K) aren't exchanged (/tg/ <c>minimum_temperature_difference</c>).</summary>
        public const float MinimumTemperatureDifference = 20f;

        /// <summary>Heat capacity space counts as (J/K), /tg/'s <c>HEAT_CAPACITY_VACUUM</c> on our joule.</summary>
        public const float SpaceHeatCapacity = 7000f * GasDefaults.JoulesPerTgJoule;

        /// <summary>
        /// Heat (J) flowing into the segment this tick: positive warms the pipe, negative cools it.
        /// </summary>
        /// <param name="segmentCapacity">The segment's share of its network's heat capacity (J/K).</param>
        public static float SegmentHeatFlow(
            float pipeTemperature,
            float segmentCapacity,
            float surroundingTemperature,
            float surroundingCapacity,
            float deltaTime)
        {
            float difference = surroundingTemperature - pipeTemperature;
            if (segmentCapacity <= 0f || surroundingCapacity <= 0f
                || System.Math.Abs(difference) < MinimumTemperatureDifference)
            {
                return 0f;
            }

            float coefficient = ConductionCoefficient * deltaTime / ReferenceTickSeconds;
            float combined = segmentCapacity * surroundingCapacity / (segmentCapacity + surroundingCapacity);
            return coefficient * difference * combined;
        }
    }
}
