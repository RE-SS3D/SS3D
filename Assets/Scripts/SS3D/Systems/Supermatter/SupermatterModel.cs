using UnityEngine;

namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// The supermatter crystal's rules with no Unity objects, ported from /tg/'s
    /// <c>SM/supermatter.dm</c> process_atmos (electricity.md §2). One <see cref="Step"/> is one /tg/
    /// tick: read the absorbed gas, then power, arcs, temperature limit, damage, and last the waste
    /// written into the absorbed gas. Each headline number keeps its factor list for the monitor.
    /// Power is in MeV, damage runs from 0 (healthy) to 100 (delamination).
    /// </summary>
    public sealed class SupermatterModel
    {
        public const string TrickleFactor = "External Power Trickle";
        public const string ExternalPowerFactor = "External Power Gain";
        public const string HeatPowerFactor = "Gas Heat Power Gain";
        public const string DecayFactor = "Internal Power Decay";
        public const string DecayNegationFactor = "Gas Power Decay Negation";
        public const string BaseTransmissionFactor = "Base Power Transmission";
        public const string GasTransmissionFactor = "Gas Power Transmission";
        public const string BaseResistanceFactor = "Base Heat Resistance";
        public const string GasResistanceFactor = "Gas Heat Resistance";
        public const string LowMolesResistanceFactor = "Low Moles Heat Resistance";
        public const string ExternalDamageFactor = "External Damage";
        public const string HeatingDamageFactor = "Heating Damage";
        public const string ChargeDamageFactor = "Charge Damage";
        public const string MolarDamageFactor = "Molar Damage";
        public const string SpaceDamageFactor = "Space Exposure Damage";
        public const string HealingFactor = "Low Temperature Healing";
        public const string BaseWasteFactor = "Base Waste Multiplier";
        public const string GasWasteFactor = "Gas Waste Multiplier";

        private static readonly float PowerlossLinearThreshold = Mathf.Sqrt(
            SupermatterConstants.PowerlossLinearRate / 3f * Mathf.Pow(SupermatterConstants.PowerlossCubicDivisor, 3f));

        private static readonly float PowerlossLinearOffset =
            -PowerlossLinearThreshold * SupermatterConstants.PowerlossLinearRate
            + Mathf.Pow(PowerlossLinearThreshold / SupermatterConstants.PowerlossCubicDivisor, 3f);

        private readonly System.Random _random;
        private float _externalPower;
        private float _externalDamage;
        private float _clock;

        public SupermatterModel(int seed = 0) => _random = new System.Random(seed);

        public SupermatterFactorList InternalEnergyFactors { get; } =
            new(TrickleFactor, ExternalPowerFactor, HeatPowerFactor, DecayFactor, DecayNegationFactor);

        public SupermatterFactorList ZapFactors { get; } = new(BaseTransmissionFactor, GasTransmissionFactor);

        public SupermatterFactorList TemperatureLimitFactors { get; } =
            new(BaseResistanceFactor, GasResistanceFactor, LowMolesResistanceFactor);

        public SupermatterFactorList DamageFactors { get; } = new(
            ExternalDamageFactor, HeatingDamageFactor, ChargeDamageFactor, MolarDamageFactor, SpaceDamageFactor, HealingFactor);

        public SupermatterFactorList WasteMultiplierFactors { get; } = new(BaseWasteFactor, GasWasteFactor);

        public SupermatterGasMix Gas { get; } = new();

        public SupermatterZapAccumulator Zaps { get; } = new();

        /// <summary>The crystal's own clock (s): <see cref="SupermatterConstants.StepSeconds"/> per step.</summary>
        public float Clock => _clock;

        /// <summary>Arcs pick their targets with the crystal's own random, so a seeded crystal replays.</summary>
        public System.Random Random => _random;

        /// <summary>Internal energy (MeV), /tg/'s <c>internal_energy</c>.</summary>
        public float InternalEnergy { get; set; }

        /// <summary>0 is healthy; above <see cref="SupermatterConstants.ExplosionPoint"/> it delaminates.</summary>
        public float Damage { get; set; }

        /// <summary>Matter waiting to become power (/tg/ <c>external_power_trickle</c>).</summary>
        public float MatterTrickle { get; private set; }

        /// <summary>Set while the final countdown runs; the countdown owns it.</summary>
        public bool CountingDown { get; set; }

        public float TemperatureLimit { get; private set; }

        public float WasteMultiplier { get; private set; }

        /// <summary>Watts each MeV puts into the arcs.</summary>
        public float ZapTransmissionRate { get; private set; }

        /// <summary>Whether the crystal's tile or a neighbour is open to space this step.</summary>
        public bool Spaced { get; private set; }

        public float IntegrityPercent => Mathf.Clamp(100f - Damage, 0f, 100f);

        public bool PastExplosionPoint => Damage > SupermatterConstants.ExplosionPoint;

        public SupermatterStatus Status
        {
            get
            {
                if (CountingDown)
                    return SupermatterStatus.Delaminating;
                if (Damage >= SupermatterConstants.EmergencyPoint)
                    return SupermatterStatus.Emergency;
                if (Damage >= SupermatterConstants.DangerPoint)
                    return SupermatterStatus.Danger;
                if (Damage >= SupermatterConstants.WarningPoint)
                    return SupermatterStatus.Warning;
                // /tg/ checks the gas before the energy; the owner put Inactive first, so a crystal not yet
                // started over a room-temperature loop doesn't read amber (2026-12-12, plan decision 65).
                if (InternalEnergy <= 0f)
                    return SupermatterStatus.Inactive;
                if (Gas.TotalMoles >= SupermatterConstants.MinimumMoleCount && Gas.Temperature > 0.8f * TemperatureLimit)
                    return SupermatterStatus.Notify;

                return SupermatterStatus.Normal;
            }
        }

        /// <summary>Power added next step (MeV), like an emitter shot (/tg/ <c>external_power_immediate</c>).</summary>
        public void AddExternalPower(float mev) => _externalPower += Mathf.Max(0f, mev);

        /// <summary>Damage added next step, scaled down near the emergency point (/tg/ <c>external_damage_immediate</c>).</summary>
        public void AddExternalDamage(float damage) => _externalDamage += Mathf.Max(0f, damage);

        /// <summary>Matter that turns into power over the next steps, e.g. something consumed.</summary>
        public void AddMatter(float matter) => MatterTrickle += Mathf.Max(0f, matter);

        /// <summary>
        /// A projectile hitting the crystal (/tg/ <c>eat_bullets</c>): every hit adds damage × 2 power, and a
        /// bullet also adds damage × 0.2 damage.
        /// </summary>
        public void AbsorbProjectile(float projectileDamage, bool bullet)
        {
            AddExternalPower(projectileDamage * SupermatterConstants.BulletEnergy);
            if (bullet)
                AddExternalDamage(projectileDamage * SupermatterConstants.BulletEnergy * SupermatterConstants.BulletDamageShare);
        }

        /// <summary>
        /// One /tg/ tick. <paramref name="absorbedMoles"/> and <paramref name="temperature"/> are the share of
        /// the tile the crystal took in; on return they hold that gas with the waste added, ready to give back.
        /// </summary>
        public void Step(float[] absorbedMoles, int gasCount, ref float temperature, bool spaced, float pressureKpa)
        {
            Spaced = spaced;
            Gas.Read(absorbedMoles, gasCount, temperature);

            CalculateInternalEnergy();
            CalculateZapTransmissionRate();
            _clock += SupermatterConstants.StepSeconds;
            Zaps.Step(InternalEnergy, ZapTransmissionRate, Damage, Gas.TotalMoles, Gas.Temperature, pressureKpa,
                _clock, SupermatterConstants.StepSeconds, _random);

            CalculateTemperatureLimit();
            CalculateDamage();
            CalculateWasteMultiplier();

            if (Gas.TotalMoles >= SupermatterConstants.MinimumMoleCount)
                SupermatterWaste.Apply(absorbedMoles, ref temperature, InternalEnergy, WasteMultiplier);
        }

        private void CalculateInternalEnergy()
        {
            SupermatterFactorList factors = InternalEnergyFactors;
            factors.Clear();

            if (MatterTrickle > 0f)
            {
                float trickle = Mathf.Max(MatterTrickle / SupermatterConstants.MatterPowerConversion, SupermatterConstants.MinimumTricklePerStep);
                factors[0] = trickle;
                MatterTrickle = Mathf.Max(0f, MatterTrickle - trickle);
            }

            factors[1] = _externalPower;
            _externalPower = 0f;
            factors[2] = Gas.HeatPowerGeneration * Gas.Temperature * SupermatterConstants.GasHeatPowerScaling;

            float momentary = InternalEnergy + factors[0] + factors[1] + factors[2];
            float decay = -PowerDecay(momentary);
            factors[3] = decay;
            factors[4] = -Gas.PowerlossInhibition * decay;

            InternalEnergy = Mathf.Max(InternalEnergy + factors.Sum(), 0f);
        }

        /// <summary>/tg/'s power loss: cubic below ~5881 MeV, then linear, joined smoothly.</summary>
        public static float PowerDecay(float power)
        {
            if (power <= 0f)
                return 0f;
            if (power < PowerlossLinearThreshold)
                return Mathf.Pow(power / SupermatterConstants.PowerlossCubicDivisor, 3f);

            return SupermatterConstants.PowerlossLinearRate * power + PowerlossLinearOffset;
        }

        private void CalculateZapTransmissionRate()
        {
            ZapFactors[0] = SupermatterConstants.BasePowerTransmissionRate;
            ZapFactors[1] = SupermatterConstants.BasePowerTransmissionRate * Gas.PowerTransmission;
            ZapTransmissionRate = Mathf.Max(ZapFactors.Sum(), 0f);
        }

        private void CalculateTemperatureLimit()
        {
            const float threshold = SupermatterConstants.HeatPenaltyThreshold;
            TemperatureLimitFactors[0] = threshold;
            TemperatureLimitFactors[1] = Gas.HeatResistance * threshold;
            TemperatureLimitFactors[2] =
                Mathf.Clamp01(2f - Gas.TotalMoles / SupermatterConstants.LowMolesFullResistance) * threshold;
            TemperatureLimit = Mathf.Max(TemperatureLimitFactors.Sum(), SupermatterConstants.CosmicBackgroundTemperature);
        }

        private void CalculateDamage()
        {
            SupermatterFactorList factors = DamageFactors;
            factors.Clear();
            float overLimit = Gas.Temperature - TemperatureLimit;

            factors[0] = _externalDamage * Mathf.Clamp01((SupermatterConstants.EmergencyPoint - Damage) / SupermatterConstants.EmergencyPoint);
            _externalDamage = 0f;
            factors[1] = Mathf.Clamp(overLimit / SupermatterConstants.HeatingDamageDivisor, 0f, SupermatterConstants.HeatingDamageMax);
            factors[2] = Mathf.Clamp(
                (InternalEnergy - SupermatterConstants.ChargeDamageThreshold) / SupermatterConstants.ChargeDamageDivisor,
                0f,
                SupermatterConstants.ChargeDamageMax);
            factors[3] = Mathf.Clamp(
                (Gas.TotalMoles - SupermatterConstants.MolePenaltyThreshold) / SupermatterConstants.MolarDamageDivisor,
                0f,
                SupermatterConstants.MolarDamageMax);

            if (Spaced)
            {
                factors[4] = Mathf.Clamp(InternalEnergy * SupermatterConstants.SpaceExposureDamagePerMeV, 0f, SupermatterConstants.SpaceExposureDamageMax);
            }
            else if (Gas.TotalMoles > 0f)
            {
                factors[5] = Mathf.Clamp(overLimit / SupermatterConstants.HealingDivisor, -SupermatterConstants.HealingMax, 0f);
            }

            Damage = Mathf.Max(Damage + factors.Sum(), 0f);
        }

        private void CalculateWasteMultiplier()
        {
            WasteMultiplierFactors[0] = 1f;
            WasteMultiplierFactors[1] = Gas.HeatModifier;
            WasteMultiplier = Mathf.Max(WasteMultiplierFactors.Sum(), SupermatterConstants.WasteMultiplierFloor);
        }
    }
}
