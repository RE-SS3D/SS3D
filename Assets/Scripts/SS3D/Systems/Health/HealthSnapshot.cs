using SS3D.Core;
using System;

namespace SS3D.Systems.Health
{
    [Serializable]
    public struct HealthSnapshot : IEquatable<HealthSnapshot>
    {
        public HealthState State;
        public SystemicPools Pools;
        public float WorstZoneBrute;
        public float WorstZoneBurn;
        public bool IsBleeding;
        public bool IsConscious;
        public bool IsCardiacArrest;
        public int BleedingZoneMask;
        public int SeveredZoneMask;
        /// <summary>
        /// Quantized per-zone bleed rates: 4 bits each in quarter steps (code = round(rate × 4), 0–3.75), so subtype
        /// rates like 0.25 and 2.25 survive. See <see cref="PackBleedingRate"/>.
        /// </summary>
        public int BleedingRatePacked;
        public float TotalBleedingRate;
        /// <summary>
        /// Quantized per-zone burn for clients (soot on the body follows it): 4 bits each in steps of
        /// <see cref="ZoneBurnStep"/>, so 0–75+. See <see cref="PackZoneBurn"/>.
        /// </summary>
        public int ZoneBurnPacked;
        public float BrainFunctionPercent;
        public float HeartFunctionPercent;
        /// <summary>Average stored function of both lungs, 0–1. One working lung reads 0.5 (health.md §3).</summary>
        public float LungFunction01;
        public float MovementSpeedMultiplier;
        public bool CanUseArms;
        public HealthCriticalFlags CriticalFlags;
        public bool CanDefibrillate;
        public HealthEnvironmentState Environment;
        /// <summary>Whole-body shock (health.md §4), 0–100+.</summary>
        public float Shock;
        /// <summary>Pain from recent hits that has not yet become shock; carried so the warning cue starts on the hit.</summary>
        public float IncomingPain;
        /// <summary>Limbs that can't be used (disabled and unsplinted, or severed), one bit per <see cref="BodyZone"/>.</summary>
        public int DisabledZoneMask;
        /// <summary>Blurred vision from a severe head wound, 0–1.</summary>
        public float HeadTraumaBlur;
        /// <summary>False while Downed or unsteady after being helped up.</summary>
        public bool CanSprint;

        /// <summary>Helped up moments ago: slower, no sprint (health.md §4).</summary>
        public bool IsUnsteady;

        /// <summary>How drunk the body is, on /tg/'s scale, in whole levels (<see cref="Drunkenness"/>).</summary>
        public float Drunk;

        /// <summary>How hard the body is tripping, 0–1 in steps of 0.05 (<see cref="Tripping"/>).</summary>
        public float Trip;

        /// <summary>A painkiller is at work: the patient's own shock and bleeding cues are hidden (health.md §6). Onlookers and scanners aren't fooled.</summary>
        public bool PainDulled;

        /// <summary>A stimulant is at work: knockdowns pass sooner and nothing shakes the body (<see cref="Nerves"/>).</summary>
        public bool Stimulated;

        /// <summary>How hard withdrawal shakes the body, 0–1 in steps of 0.05.</summary>
        public float Shake;

        /// <summary>The stage of the body's worst withdrawal, 0 for none (<see cref="Addiction"/>). Stamina comes back slower for it.</summary>
        public int Withdrawal;

        /// <summary>Blinded by a flash (<see cref="Senses"/>).</summary>
        public SenseLoss Flash;

        /// <summary>Deafened by a bang (<see cref="Senses"/>).</summary>
        public SenseLoss Deafness;

        public bool IsDowned => State == HealthState.Downed;

        public bool IsZoneDisabled(BodyZone zone) => (DisabledZoneMask & (1 << (int)zone)) != 0;

        /// <summary>Whether the arm on this side can hold and use things.</summary>
        public bool CanUseArm(BodyZone arm) => CanUseArms && !IsZoneDisabled(arm);

        public bool IsZoneBleeding(BodyZone zone)
        {
            return (BleedingZoneMask & (1 << (int)zone)) != 0;
        }

        public bool IsZoneSevered(BodyZone zone)
        {
            return (SeveredZoneMask & (1 << (int)zone)) != 0;
        }

        public float GetZoneBleedingRate(BodyZone zone)
        {
            int index = (int)zone;
            if (index < 0 || index >= HealthConstants.ZoneCount)
            {
                return 0f;
            }

            int code = (BleedingRatePacked >> (index * BleedingRateBits)) & BleedingRateMask;
            return code * BleedingRateStep;
        }

        /// <summary>One zone's burn from <see cref="ZoneBurnPacked"/>, to <see cref="ZoneBurnStep"/>.</summary>
        public float GetZoneBurn(BodyZone zone)
        {
            int index = (int)zone;
            if (index < 0 || index >= HealthConstants.ZoneCount)
            {
                return 0f;
            }

            return ((ZoneBurnPacked >> (index * ZoneBurnBits)) & ZoneBurnMask) * ZoneBurnStep;
        }

        public const int ZoneBurnBits = 4;
        private const int ZoneBurnMask = (1 << ZoneBurnBits) - 1;
        public const float ZoneBurnStep = 5f;

        /// <summary>One zone's burn as a <see cref="ZoneBurnBits"/>-bit code, rounded to the nearest step.</summary>
        public static int PackZoneBurn(float burn)
        {
            int code = (int)Math.Round(burn / ZoneBurnStep);
            return Math.Clamp(code, 0, ZoneBurnMask);
        }

        public const int BleedingRateBits = 4;
        private const int BleedingRateMask = (1 << BleedingRateBits) - 1;
        private const float BleedingRateStep = 0.25f;

        /// <summary>One zone's bleed rate as a <see cref="BleedingRateBits"/>-bit code, rounded to the nearest quarter.</summary>
        public static int PackBleedingRate(float rate)
        {
            int code = (int)Math.Round(rate / BleedingRateStep);
            return Math.Clamp(code, 0, BleedingRateMask);
        }

        public static HealthSnapshot Default => new()
        {
            State = HealthState.Healthy,
            Pools = SystemicPools.Default,
            WorstZoneBrute = 0f,
            WorstZoneBurn = 0f,
            IsBleeding = false,
            IsConscious = true,
            IsCardiacArrest = false,
            BleedingZoneMask = 0,
            SeveredZoneMask = 0,
            BleedingRatePacked = 0,
            ZoneBurnPacked = 0,
            TotalBleedingRate = 0f,
            BrainFunctionPercent = 100f,
            HeartFunctionPercent = 100f,
            LungFunction01 = 1f,
            MovementSpeedMultiplier = 1f,
            CanUseArms = true,
            CriticalFlags = HealthCriticalFlags.None,
            CanDefibrillate = false,
            Environment = HealthEnvironmentState.SafeDefault,
            Shock = 0f,
            IncomingPain = 0f,
            DisabledZoneMask = 0,
            HeadTraumaBlur = 0f,
            CanSprint = true,
            IsUnsteady = false,
            Drunk = 0f,
            Trip = 0f,
            PainDulled = false,
            Stimulated = false,
            Shake = 0f,
            Withdrawal = 0,
            Flash = default,
            Deafness = default,
        };

        // A synced struct: without IEquatable, FishNet's SyncVar compare boxes it and reflects over every field each tick.
        public bool Equals(HealthSnapshot other) => BlittableEquality.Equal(this, other);

        public override bool Equals(object obj) => obj is HealthSnapshot other && Equals(other);

        public override int GetHashCode() => BlittableEquality.Hash(this);
    }
}
