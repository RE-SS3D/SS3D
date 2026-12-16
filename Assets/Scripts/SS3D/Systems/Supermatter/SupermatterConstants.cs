namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// /tg/'s supermatter numbers (<c>code/__DEFINES/supermatter.dm</c>, <c>SM/supermatter.dm</c>), carried
    /// over as they are. "Per step" means one /tg/ <c>process_atmos()</c> call, every <see cref="StepSeconds"/>.
    /// </summary>
    public static class SupermatterConstants
    {
        /// <summary>/tg/'s <c>SSair</c> wait: the crystal steps this often (s) of atmos time.</summary>
        public const float StepSeconds = 0.5f;

        /// <summary>Share of its tile's gas the engine crystal takes in each step and gives back.</summary>
        public const float AbsorptionRatio = 0.15f;

        /// <summary>/tg/ <c>MINIMUM_MOLE_COUNT</c>: less absorbed gas than this counts as none.</summary>
        public const float MinimumMoleCount = 0.01f;

        /// <summary>/tg/ <c>TCMB</c> (K), the floor of the temperature limit and of waste heat.</summary>
        public const float CosmicBackgroundTemperature = 2.7f;

        // Internal energy.
        public const float MatterPowerConversion = 10f;
        public const float MinimumTricklePerStep = 40f;
        public const float GasHeatPowerScaling = 1f / 6f;
        public const float PowerlossCubicDivisor = 500f;
        public const float PowerlossLinearRate = 0.83f;

        // Zaps.
        public const float BasePowerTransmissionRate = 1040f;
        public const float ZapEnergyDischargePortion = 0.1f;
        public const float NormalZapCutoff = 240_000f;
        public const float ZapBaseIntervalSeconds = 4f;
        public const float ZapIntervalPerMeV = 0.001f;
        public const float HighPowerZapCutoffMin = 140_000f;
        public const float HighPowerZapCutoffMax = 1_200_000f;

        // Temperature limit.
        public const float HeatPenaltyThreshold = 313.15f;
        public const float LowMolesFullResistance = 100f;

        // Damage.
        public const float HeatingDamageDivisor = 24000f;
        public const float HeatingDamageMax = 0.15f;
        public const float ChargeDamageThreshold = 5000f;
        public const float ChargeDamageDivisor = 40000f;
        public const float ChargeDamageMax = 0.1f;
        public const float MolePenaltyThreshold = 1800f;
        public const float MolarDamageDivisor = 3200f;
        public const float MolarDamageMax = 0.1f;
        public const float SpaceExposureDamagePerMeV = 0.000125f;
        public const float SpaceExposureDamageMax = 1f;
        public const float HealingDivisor = 6000f;
        public const float HealingMax = 0.1f;

        // Damage points (0 is a healthy crystal).
        public const float WarningPoint = 5f;
        public const float DangerPoint = 60f;
        public const float EmergencyPoint = 75f;
        public const float ExplosionPoint = 100f;

        // Waste.
        public const float WasteMultiplierFloor = 0.5f;
        public const float ReactionPowerModifier = 0.65f;
        public const float ThermalReleaseModifier = 4f;
        public const float WasteTemperatureCapPerMultiplier = 2500f;
        public const float PlasmaReleaseModifier = 650f;
        public const float OxygenReleaseModifier = 340f;
        public const float ZeroCelsius = 273.15f;

        // Hits (SM/supermatter_hit_procs.dm eat_bullets).
        public const float BulletEnergy = 2f;
        public const float BulletDamageShare = 0.1f;

        /// <summary>Power above which (or damage above <see cref="DangerPoint"/>) the high-energy zaps fire.</summary>
        public const float HighPowerThreshold = 5000f;
    }
}
