using UnityEngine;

namespace SS3D.Systems.Atmospherics.Canisters
{
    /// <summary>
    /// Pure /tg/station rules for handheld gas tanks (<c>code/game/objects/items/tanks/tanks.dm</c>), adapted to
    /// SS3D's 3D puncture and atmospherics simulation:
    /// - Tanks leak once integrity drops below 50%, or immediately from a puncture hole, scaling up with wear.
    /// - Ambient heat conducts into internal gas, raising internal pressure via the ideal gas law.
    /// - Excessive pressure (30/35/40 atm, /tg/ <c>TANK_LEAK/RUPTURE/FRAGMENT_PRESSURE</c>) and high ambient heat
    ///   strain casing integrity and can cause an explosive overpressure rupture.
    /// </summary>
    public static class HandheldTankRules
    {
        public const float AtmosphereKpa = AtmosConstants.StandardPressure;

        /// <summary>/tg/ <c>tanks.dm</c>: handheld tanks begin leaking below 50% integrity.</summary>
        public const float LeakIntegrityThreshold = 0.5f;

        /// <summary>/tg/ <c>TANK_LEAK_PRESSURE</c> (30 atm): internal pressure strains casing and starts relief venting.</summary>
        public const float LeakPressureKpa = AtmosphereKpa * 30f;

        /// <summary>/tg/ <c>TANK_RUPTURE_PRESSURE</c> (35 atm): severe overpressure; destruction here causes explosive rupture.</summary>
        public const float RupturePressureKpa = AtmosphereKpa * 35f;

        /// <summary>/tg/ <c>TANK_FRAGMENT_PRESSURE</c> (40 atm): catastrophic overpressure triggers immediate explosive rupture.</summary>
        public const float FragmentPressureKpa = AtmosphereKpa * 40f;

        /// <summary>Ambient temperature above which heat begins damaging the tank casing (300 °C).</summary>
        public const float ThermalDamageStartK = 573.15f;

        /// <summary>Exponential conduction rate per second toward ambient room temperature.</summary>
        public const float ThermalConductionRate = 0.25f;

        /// <summary>Maximum directional puncture holes tracked on a handheld tank.</summary>
        public const int MaxHoles = 4;

        /// <summary>Flow (moles/s) that draws a handheld tank's directional gas jet at full intensity.</summary>
        public const float FullJetMolesPerSecond = 100f;

        /// <summary>
        /// Share of its gas each hole lets out per second, more as the casing wears: a shot tank loses nine tenths of its
        /// pressure in about 5 s.
        /// </summary>
        public const float HoleLeakRate = 0.3f;

        /// <summary>Minimum remaining gas moles required for an explosive overpressure rupture.</summary>
        public const float MinExplosiveMoles = 0.5f;

        /// <summary>Nominal tank volumes (in SS3D cell units where 2.5 = 1 tile) at /tg/ spawn pressures; the amounts are ours.</summary>
        public const float OxygenTankVolume = 1.002f;      // 250 mol at 293.15 K ≈ 6 atm (/tg/ O2 tank)
        public const float EmergencyTankVolume = 0.0866f;  // 36 mol at 293.15 K ≈ 10 atm (/tg/ 3 L emergency O2 tank)
        public const float PlasmaTankVolume = 0.963f;      // 120 mol at 293.15 K ≈ 3 atm (/tg/ plasma tank)

        /// <summary>Internal gas pressure (kPa) from ideal gas law.</summary>
        public static float ComputePressureKpa(float totalMoles, float temperatureK, float volume)
        {
            if (totalMoles <= 0f || volume <= 0f || temperatureK <= 0f)
                return 0f;

            return totalMoles * Jobs.AtmosFluxConstants.GasConstant * temperatureK / volume / 1000f;
        }

        /// <summary>Moves internal gas temperature toward <paramref name="ambientK"/> over <paramref name="deltaTime"/>.</summary>
        public static float ConductTemperature(float currentK, float ambientK, float deltaTime)
        {
            if (deltaTime <= 0f || ambientK <= 0f)
                return currentK;

            float factor = 1f - Mathf.Exp(-ThermalConductionRate * deltaTime);
            return Mathf.Lerp(currentK, ambientK, factor);
        }

        /// <summary>
        /// Direct heat impulse when a flame, spark or blast exposes the tank's tile.
        /// Moves tank temperature partway toward <paramref name="sourceTemperatureK"/> if hotter.
        /// </summary>
        public static float ApplyHeatSpike(float currentK, float sourceTemperatureK)
        {
            if (sourceTemperatureK <= currentK)
                return currentK;

            return Mathf.Lerp(currentK, sourceTemperatureK, 0.35f);
        }

        /// <summary>
        /// Structural integrity damage per second from ambient heat and internal overpressure.
        /// Zero under normal room conditions.
        /// </summary>
        public static float ComputeStressDamagePerSecond(float pressureKpa, float ambientK)
        {
            float damage = 0f;
            if (ambientK >= ThermalDamageStartK)
            {
                // ~2.5 force/sec in a 1000 K fire (destroys a 16 HP tank in ~6 s if it doesn't overpressure first).
                damage += (ambientK - ThermalDamageStartK) / 250f * 1.5f;
            }

            if (pressureKpa >= LeakPressureKpa)
            {
                float overAtm = (pressureKpa - LeakPressureKpa) / AtmosphereKpa;
                // Gentle strain at 30 atm, escalating steeply above 35 atm.
                float scale = pressureKpa >= RupturePressureKpa ? 0.6f : 0.25f;
                damage += Mathf.Max(0.25f, overAtm * scale);
            }

            return damage;
        }

        /// <summary>
        /// Effective leak rate (same scale as <see cref="CanisterRelease.ReleaseMoles"/>).
        /// Starts below 50% integrity (/tg/), immediately on any puncture (SS3D 3D addition), or at overpressure relief,
        /// and increases as integrity drops and punctures accumulate.
        /// </summary>
        public static float ComputeLeakRate(float integrityFraction, int holes, float pressureKpa)
        {
            float clamped = Mathf.Clamp01(integrityFraction);
            float wearRate = 0f;
            if (clamped < LeakIntegrityThreshold)
            {
                float severity = (LeakIntegrityThreshold - clamped) / LeakIntegrityThreshold;
                wearRate = Mathf.Lerp(0.015f, 0.14f, severity * severity);
            }

            float holeRate = 0f;
            if (holes > 0)
            {
                int count = Mathf.Min(holes, MaxHoles);
                float wearBoost = 1f + (1f - clamped) * 1.5f;
                holeRate = count * HoleLeakRate * wearBoost;
            }

            float reliefRate = 0f;
            if (pressureKpa >= LeakPressureKpa)
            {
                float over = Mathf.Clamp01((pressureKpa - LeakPressureKpa) / (FragmentPressureKpa - LeakPressureKpa));
                reliefRate = Mathf.Lerp(0.03f, 0.12f, over);
            }

            return Mathf.Max(wearRate + holeRate, reliefRate);
        }

        /// <summary>Moles released in <paramref name="deltaTime"/>, strictly capped by <paramref name="availableMoles"/>.</summary>
        public static float ComputeLeakMoles(float availableMoles, float tankPressureKpa, float roomPressureKpa,
            float tankTemperatureK, float leakRate, float deltaTime)
        {
            if (availableMoles <= 0f || leakRate <= 0f || deltaTime <= 0f)
                return 0f;

            if (tankPressureKpa <= roomPressureKpa + 1f)
                return 0f;

            // Pressure-driven release scaled to handheld tank scale, never exceeding remaining contents.
            float pressureRatio = Mathf.Clamp01((tankPressureKpa - roomPressureKpa) / Mathf.Max(tankPressureKpa, 1f));
            float moles = availableMoles * leakRate * pressureRatio * deltaTime;
            // Ensure small residual pressure still drains smoothly rather than stalling forever.
            float minDrain = Mathf.Min(availableMoles, 0.05f * leakRate * deltaTime);
            return Mathf.Clamp(Mathf.Max(moles, minDrain), 0f, availableMoles);
        }

        /// <summary>Whether catastrophic overpressure immediately bursts the tank explosively.</summary>
        public static bool ShouldFragmentImmediately(float pressureKpa, float totalMoles) =>
            totalMoles >= MinExplosiveMoles && pressureKpa >= FragmentPressureKpa;

        /// <summary>Whether destroying the tank at its current pressure produces an explosive rupture.</summary>
        public static bool ShouldExplodeOnDestroy(float pressureKpa, float totalMoles) =>
            totalMoles >= MinExplosiveMoles && pressureKpa >= RupturePressureKpa;

        /// <summary>Blast yield and falloff for an explosive overpressure rupture, scaled by pressure and gas mass.</summary>
        public static void ComputeExplosiveRuptureBlast(float pressureKpa, float totalMoles,
            out float yield, out float falloff, out bool smallSound)
        {
            if (totalMoles < MinExplosiveMoles || pressureKpa < LeakPressureKpa)
            {
                yield = 0f;
                falloff = 30f;
                smallSound = true;
                return;
            }

            float pressureFactor = Mathf.Clamp01((pressureKpa - LeakPressureKpa) / (AtmosphereKpa * 25f));
            float massFactor = Mathf.Clamp01(Mathf.Sqrt(totalMoles / 200f));
            float power = Mathf.Clamp01(0.35f + 0.45f * pressureFactor + 0.2f * massFactor);
            yield = Mathf.Lerp(40f, 115f, power);
            falloff = Mathf.Lerp(32f, 24f, power);
            smallSound = yield < 55f;
        }
    }
}
