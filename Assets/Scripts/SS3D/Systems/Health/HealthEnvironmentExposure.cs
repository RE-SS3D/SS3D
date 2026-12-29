using System;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Pure helpers for turf → health exposure: breathability, toxin intake, env burn, alerts.
    /// The sample of a body's whole environment lives on <see cref="HumanHealthController"/>.
    /// </summary>
    public static class HealthEnvironmentExposure
    {
        /// <summary>O₂ partial pressure in kPa (mole fraction × total pressure).</summary>
        public static float OxygenPartialPressureKpa(float oxygenMoleFraction, float pressureKpa)
        {
            if (pressureKpa <= 0f || oxygenMoleFraction <= 0f)
            {
                return 0f;
            }

            return oxygenMoleFraction * pressureKpa;
        }

        /// <summary>
        /// 1 at/above comfortable PO₂, 0 at/below unbreathable. Station air (~20 kPa PO₂) stays full.
        /// </summary>
        public static float NormalizeBreathability(float oxygenMoleFraction, float pressureKpa, bool isVacuum)
        {
            if (isVacuum || pressureKpa <= 0f)
            {
                return 0f;
            }

            float po2 = OxygenPartialPressureKpa(oxygenMoleFraction, pressureKpa);
            if (po2 >= HealthConstants.OxygenPartialPressureComfortableKpa)
            {
                return 1f;
            }

            if (po2 <= HealthConstants.OxygenPartialPressureUnbreathableKpa)
            {
                return 0f;
            }

            return Mathf.InverseLerp(
                HealthConstants.OxygenPartialPressureUnbreathableKpa,
                HealthConstants.OxygenPartialPressureComfortableKpa,
                po2);
        }

        /// <summary>
        /// Server: the moles of tobacco smoke in the tile <paramref name="body"/> stands in (smoking.md §6a). None where no air is
        /// simulated, nor in a disposal pipe (disposal.md §8).
        /// </summary>
        public static float TobaccoSmokeMolesRound(GameObject body)
        {
            return !StowRegistry.IsInPipe(body) && SubSystems.TryGet(out AtmosSubSystem atmos) && atmos.Simulation != null
                && atmos.Simulation.TryGetGasMoles(TileMaps.TileUnder(body.transform.position), AtmosConstants.TobaccoSmoke, out float moles) ? moles : 0f;
        }

        /// <summary>
        /// Moles of plasma a breath draws (2026-12_matter-model.md Decision 78): the breath's air, its plasma by mole fraction,
        /// scaled by the lungs as the O₂ breath is (<see cref="BreathOxygenMoles"/>), breathable air or not.
        /// </summary>
        public static float InhaledPlasmaMoles(float plasmaMoleFraction, float lungFunction01)
        {
            if (plasmaMoleFraction <= 0f || lungFunction01 <= 0f)
            {
                return 0f;
            }

            return HealthConstants.BreathAirMolesPerTick * Mathf.Clamp01(plasmaMoleFraction) * Mathf.Min(1f, 2f * Mathf.Clamp01(lungFunction01));
        }

        /// <summary>
        /// One breath's plasma from <paramref name="from"/> (the cell, or the tank on internals) into the blood through the
        /// ledger, where plasma's body effect poisons (Decision 79). Returns the moles moved.
        /// </summary>
        public static float InhalePlasma(MatterLedger ledger, MatterSite from, MatterSite blood, float plasmaMoleFraction, float lungFunction01)
        {
            float moles = InhaledPlasmaMoles(plasmaMoleFraction, lungFunction01);
            if (ledger == null || from.IsNone || blood.IsNone || moles <= 0f)
            {
                return 0f;
            }

            return ledger.TransferNow(from, blood, CoreReagents.Plasma, moles, BodyReagents.BodyKelvin, MatterAccount.Metabolism);
        }

        /// <summary>
        /// Per-zone burn from ambient temperature and fire. Pressure is not burn —
        /// use <see cref="PressureLungDamage"/> for barotrauma. A seal stops cold and
        /// scales heat and fire down by <paramref name="heatProtection"/>; a punctured suit
        /// scales cold down by <paramref name="coldProtection"/> (armor.md §1, §3).
        /// </summary>
        public static float EnvironmentalBurnDamage(
            float temperatureKelvin,
            float burnIntensity,
            bool isSealed = false,
            float heatProtection = 0f,
            float coldProtection = 0f)
        {
            float burn = 0f;

            if (temperatureKelvin >= AirAlarmConstants.HighTemperatureKelvin)
            {
                burn += (temperatureKelvin - AirAlarmConstants.HighTemperatureKelvin)
                    * HealthConstants.HotDamageBurnPerKelvin;
            }

            if (!isSealed && temperatureKelvin <= HealthConstants.ColdDamageTemperatureKelvin)
            {
                burn += (HealthConstants.ColdDamageTemperatureKelvin - temperatureKelvin)
                    * HealthConstants.ColdDamageBurnPerKelvin
                    * (1f - Mathf.Clamp01(coldProtection));
            }

            if (burnIntensity > 0f)
            {
                burn += burnIntensity * HealthConstants.FireBurnPerIntensity;
            }

            float exposed = Math.Min(burn, HealthConstants.MaxEnvironmentalBurnPerZonePerTick);
            return isSealed ? exposed * (1f - Mathf.Clamp01(heatProtection)) : exposed;
        }

        /// <summary>The part of <see cref="EnvironmentalBurnDamage"/> that is heat and fire, without the cold's.</summary>
        public static float HeatBurnDamage(HealthEnvironmentState env) => EnvironmentalBurnDamage(
            Mathf.Max(env.TemperatureKelvin, HealthConstants.ColdDamageTemperatureKelvin), env.BurnIntensity, env.IsSealed, env.HeatProtection);

        /// <summary>
        /// Lung function drain from vacuum / low / high pressure (barotrauma).
        /// Station pressure returns 0. Applied equally to left and right lung. A seal stops it.
        /// </summary>
        public static float PressureLungDamage(float pressureKpa, bool isVacuum, bool isSealed = false)
        {
            if (isSealed)
            {
                return 0f;
            }

            if (isVacuum || pressureKpa <= 0f)
            {
                return Math.Min(
                    HealthConstants.VacuumLungDamagePerTick,
                    HealthConstants.MaxPressureLungDamagePerTick);
            }

            float damage = 0f;

            if (pressureKpa < AirAlarmConstants.LowPressureKpa)
            {
                damage += (AirAlarmConstants.LowPressureKpa - pressureKpa)
                    * HealthConstants.LowPressureLungDamagePerKpa;
            }

            if (pressureKpa > AirAlarmConstants.HighPressureKpa)
            {
                damage += (pressureKpa - AirAlarmConstants.HighPressureKpa)
                    * HealthConstants.HighPressureLungDamagePerKpa;
            }

            return Math.Min(damage, HealthConstants.MaxPressureLungDamagePerTick);
        }

        public static HealthEnvironmentState FromTileSample(
            AtmosAreaSample sample,
            bool isVacuum,
            float burnIntensity)
        {
            float breathability = NormalizeBreathability(
                sample.OxygenMoleFraction,
                sample.AveragePressureKpa,
                isVacuum);

            return new HealthEnvironmentState
            {
                HasSample = true,
                IsVacuum = isVacuum,
                AtmosphereBreathability = breathability,
                TemperatureKelvin = sample.TemperatureKelvin,
                PressureKpa = sample.AveragePressureKpa,
                BurnIntensity = burnIntensity,
                PlasmaMoleFraction = sample.PlasmaMoleFraction,
                OxygenMoleFraction = sample.OxygenMoleFraction,
            };
        }

        public static HealthEnvironmentState FromVacuumCell(float temperatureKelvin, float burnIntensity)
        {
            return new HealthEnvironmentState
            {
                HasSample = true,
                IsVacuum = true,
                AtmosphereBreathability = 0f,
                TemperatureKelvin = temperatureKelvin,
                PressureKpa = 0f,
                BurnIntensity = burnIntensity,
                PlasmaMoleFraction = 0f,
                OxygenMoleFraction = 0f,
            };
        }

        /// <summary>
        /// Replaces room air with the tank's mix, leaving pressure and temperature to the seal.
        /// An empty tank supplies nothing, however good the room is (armor.md §3).
        /// </summary>
        public static HealthEnvironmentState BreatheFromTank(HealthEnvironmentState env, GasTankMix mix, float tankFill)
        {
            env.OnInternals = true;
            env.TankFill = tankFill;
            env.OxygenMoleFraction = mix.OxygenFraction;
            env.PlasmaMoleFraction = mix.PlasmaFraction;
            env.AtmosphereBreathability = NormalizeBreathability(
                mix.OxygenFraction,
                AtmosConstants.StandardPressure,
                isVacuum: false);
            return env;
        }

        /// <summary>
        /// Breath moles of O₂ to pull this tick (0 when unbreathable / disabled). One working lung
        /// (lung function 0.5) draws a full breath: the draw scales with min(1, 2 × lung function).
        /// </summary>
        public static float BreathOxygenMoles(float atmosphereBreathability, float lungFunction01)
        {
            if (atmosphereBreathability <= 0f || lungFunction01 <= 0f)
            {
                return 0f;
            }

            return HealthConstants.BreathOxygenMolesPerTick
                * atmosphereBreathability
                * Mathf.Min(1f, 2f * Mathf.Clamp01(lungFunction01));
        }

        /// <summary>
        /// One breath, a linked swap through the ledger (Decision 67): up to <paramref name="oxygenMoles"/> of O₂ from the cell
        /// to metabolism, and as many moles of CO₂ as were taken from metabolism to the cell at its temperature. Returns the
        /// moles taken (0 off the grid or with no oxygen there).
        /// </summary>
        public static float ExchangeBreath(AtmosLedgerSite cells, TileCoord coord, float oxygenMoles)
        {
            if (cells == null || oxygenMoles <= 0f)
            {
                return 0f;
            }

            float removed = cells.TakeGasNow(coord, AtmosConstants.Oxygen, oxygenMoles, MatterAccount.Metabolism);
            if (removed > 0f)
            {
                cells.GiveGasNow(coord, AtmosConstants.CarbonDioxide, removed, 0f, MatterAccount.Metabolism);
            }

            return removed;
        }
    }
}
