using UnityEngine;

namespace SS3D.Systems.Atmospherics.Canisters
{
    /// <summary>How near a casing is to what it can hold.</summary>
    public enum CasingStrain : byte
    {
        None = 0,

        /// <summary>Close to its limit: it groans and takes no wear yet.</summary>
        Near = 1,

        /// <summary>Over its limit: it wears, leaks and bursts.</summary>
        Over = 2,
    }

    /// <summary>
    /// How fast too much pressure or a hot fire wears a canister's casing (atmospherics.md §6). The rates are /tg/'s
    /// (<c>portable_atmospherics.dm take_atmos_damage</c>, <c>canister.dm atmos_expose</c>), as a share of the casing
    /// between whole and burst, so canisters and large tanks follow one rule.
    /// </summary>
    public static class CanisterStress
    {
        /// <summary>Owner, 2026-12-16: 10,000 kPa, not /tg/'s 500,000, which play never reaches. A full canister passes it at about 640 K.</summary>
        public const float CanisterLimitKpa = 10000f;

        /// <summary>/tg/ large tank <c>max_pressure</c> (<c>components/tank.dm</c>).</summary>
        public const float TankLimitKpa = 46000f;

        /// <summary>
        /// What a casing at the point of bursting still holds of its limit (owner, 2026-12-16: damage lowers the limit).
        /// Half keeps a full canister at room temperature (4,560 kPa) safe however worn, so its leak decides, not its age.
        /// </summary>
        public const float WornLimitShare = 0.5f;

        /// <summary>
        /// The share of its limit at which a casing starts to groan, before any wear (owner, 2026-12-16; /tg/ warns only
        /// once the damage runs). A full canister passes it at about 510 K.
        /// </summary>
        public const float WarningShare = 0.8f;

        /// <summary>/tg/: 5 damage every 0.5 s of the 180 between a canister's 300 integrity and its failure at 40%.</summary>
        public const float SecondsToBurst = 18f;

        /// <summary>/tg/ clamps pressure damage to 5–50 a tick: ten times the slowest.</summary>
        public const float MaxPressureFactor = 10f;

        /// <summary>/tg/ canister <c>TEMPERATURE_RESISTANCE</c>: air hotter than 1000 °C wears the casing.</summary>
        public const float FireKelvin = 1273.15f;

        /// <summary>
        /// Share of the gap to the air's temperature the gas inside closes each second (SS3D's addition; /tg/ canisters
        /// don't trade heat). An insulated casing: a full canister holds the heat of some 36 tiles of air, so at 2% a hot one
        /// set off the room's air alarm within seconds (owner, 2026-12-16). A fire bursts it by wearing the casing instead.
        /// </summary>
        public const float ConductionRate = 0.0002f;

        /// <summary>Nearer the air than this it trades no heat, so a store full of canisters costs nothing.</summary>
        public const float SleepKelvin = 1f;

        private const float SlowestCreakSeconds = 3f;
        private const float FastestCreakSeconds = 0.5f;

        /// <summary>The pressure a casing with <paramref name="integrity"/> (0–1) left can hold.</summary>
        public static float LimitKpa(float ratedKpa, float integrity) =>
            ratedKpa * Mathf.Lerp(WornLimitShare, 1f, integrity);

        public static CasingStrain StrainAt(float pressureKpa, float limitKpa) =>
            pressureKpa > limitKpa ? CasingStrain.Over
            : pressureKpa > limitKpa * WarningShare ? CasingStrain.Near
            : CasingStrain.None;

        /// <summary>The share of a whole casing that wears away each second.</summary>
        public static float WearPerSecond(float pressureKpa, float limitKpa, float airKelvin)
        {
            float pressure = limitKpa > 0f && pressureKpa > limitKpa ? Mathf.Min(pressureKpa / limitKpa, MaxPressureFactor) : 0f;
            float fire = airKelvin > FireKelvin ? 1f : 0f;
            return (pressure + fire) / SecondsToBurst;
        }

        /// <summary>Seconds between creaks: they quicken as the casing wears, so the ear can tell how long is left.</summary>
        public static float CreakSeconds(float integrity) => Mathf.Lerp(FastestCreakSeconds, SlowestCreakSeconds, integrity);
    }
}
