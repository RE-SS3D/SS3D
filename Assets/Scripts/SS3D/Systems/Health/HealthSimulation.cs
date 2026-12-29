using System;
using System.Collections.Generic;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Pure health simulation math — testable without Unity/FishNet.
    /// </summary>
    public static class HealthSimulation
    {
        public static float SumBleedingRates(IReadOnlyList<ZoneDamageState> zones)
        {
            float total = 0f;
            for (int i = 0; i < zones.Count; i++)
            {
                total += zones[i].BleedingRate;
            }

            return total;
        }

        /// <summary>
        /// Blood capacity left, as a share of a healthy body's (1 = whole). Each severed arm takes
        /// <see cref="HealthConstants.SeveredArmBloodCapacityShare"/> with it, each leg
        /// <see cref="HealthConstants.SeveredLegBloodCapacityShare"/>; the head is excluded. The limb's blood leaves with
        /// it, so severing never changes the blood ratio. Derived from the severed zones, so a full reset restores it.
        /// </summary>
        public static float BloodCapacity(IReadOnlyList<ZoneDamageState> zones)
        {
            float capacity = 1f;
            if (zones == null)
            {
                return capacity;
            }

            for (int i = 0; i < zones.Count; i++)
            {
                if (zones[i].IsSevered)
                {
                    capacity -= SeveredBloodCapacityShare((BodyZone)i);
                }
            }

            return capacity;
        }

        public static float SeveredBloodCapacityShare(BodyZone zone)
        {
            return zone switch
            {
                BodyZone.LeftArm or BodyZone.RightArm => HealthConstants.SeveredArmBloodCapacityShare,
                BodyZone.LeftLeg or BodyZone.RightLeg => HealthConstants.SeveredLegBloodCapacityShare,
                _ => 0f,
            };
        }

        public static float GetOrganFunction(IReadOnlyList<OrganState> organs, OrganType type, float bloodVolumeRatio = 1f)
        {
            float stored = OrganSimulation.GetStoredOrganFunction(organs, type);
            return OrganSimulation.EffectiveOrganFunction(stored, bloodVolumeRatio);
        }

        public static float LungIntake(IReadOnlyList<OrganState> organs, float atmosphereO2 = 1f, float bloodVolumeRatio = 1f)
        {
            float left = GetOrganFunction(organs, OrganType.LeftLung, bloodVolumeRatio) / 100f;
            float right = GetOrganFunction(organs, OrganType.RightLung, bloodVolumeRatio) / 100f;
            return (left + right) * 0.5f * atmosphereO2 * HealthConstants.BaseOxygenDemand;
        }

        public static float HeartDelivery(IReadOnlyList<OrganState> organs, float bloodVolumeRatio)
        {
            float heart = GetOrganFunction(organs, OrganType.Heart, bloodVolumeRatio) / 100f;
            float deliveryVolume = MathF.Pow(Math.Max(bloodVolumeRatio, 0f), HealthConstants.BloodDeliveryVolumeExponent);
            return heart * deliveryVolume * HealthConstants.BaseOxygenDemand;
        }

        public static float LiverClearance(IReadOnlyList<OrganState> organs, float bloodVolumeRatio = 1f)
        {
            float liver = GetOrganFunction(organs, OrganType.Liver, bloodVolumeRatio) / 100f;
            float renal = liver * HealthConstants.RenalClearanceFactor;
            return (liver + renal) * HealthConstants.LiverClearanceRate;
        }

        /// <summary>Average stored function of the two lungs, 0–1 (blood perfusion not applied).</summary>
        public static float StoredLungFunction01(IReadOnlyList<OrganState> organs)
        {
            float left = OrganSimulation.GetStoredOrganFunction(organs, OrganType.LeftLung);
            float right = OrganSimulation.GetStoredOrganFunction(organs, OrganType.RightLung);
            return Math.Clamp((left + right) / 200f, 0f, 1f);
        }

        /// <summary>
        /// Oxy debt change per tick before the low-blood term (health.md §2, §3). <paramref name="healthyDelta"/> is
        /// the healthy-lung, full-air delta at this blood ratio (heart and blood). Breath (air × lungs) sets its own
        /// delta, Base · (1 − 2·breath), and the worse of the two wins: the weakest link sets the pace, so lung and
        /// heart damage don't stack. One working lung or 12 kPa O₂ holds a resting body level, and either one lower
        /// builds debt. No air or no lungs at all is the vacuum branch: the full demand goes unmet. Capped at that demand.
        /// </summary>
        public static float OxyDelta(float healthyDelta, float atmosphereO2, float lungFunction01)
        {
            float breath = Math.Max(atmosphereO2, 0f) * Math.Clamp(lungFunction01, 0f, 1f);
            if (breath <= 0f)
            {
                return HealthConstants.BaseOxygenDemand;
            }

            float breathDelta = HealthConstants.BaseOxygenDemand * (1f - 2f * breath);
            return Math.Min(Math.Max(healthyDelta, breathDelta), HealthConstants.BaseOxygenDemand);
        }

        /// <summary>Whether any of <paramref name="modifiers"/> stops toxin recovery this tick.</summary>
        public static bool IsToxinRecoveryStopped(List<IHealthEffectModifier> modifiers)
        {
            for (int i = 0; i < modifiers.Count; i++)
            {
                if (modifiers[i].StopsToxinRecovery)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Whether any of <paramref name="modifiers"/> stops the breath this tick.</summary>
        public static bool IsBreathStopped(List<IHealthEffectModifier> modifiers)
        {
            for (int i = 0; i < modifiers.Count; i++)
            {
                if (modifiers[i].StopsBreath)
                {
                    return true;
                }
            }

            return false;
        }

        public static SystemicPools TickPools(
            SystemicPools pools,
            IReadOnlyList<ZoneDamageState> zones,
            IReadOnlyList<OrganState> organs,
            float atmosphereO2 = 1f,
            float toxinIntake = HealthConstants.BaseToxinIntake,
            bool toxinRecoveryStopped = false)
        {
            // A fixed amount of a healthy body's blood per tick, so a smaller body loses a bigger share of what it has.
            float bloodDelta = -SumBleedingRates(zones) * HealthConstants.BleedingBloodDrainScale / BloodCapacity(zones);
            // Healthy lungs in full air: the bleed-tuned formula, so oxy critical still lands after blood
            // critical (LowBloodOxyDebtGainScale). Lung damage and thin air can only slow recovery or build
            // debt; before slice 4a they were added as intake, so a hurt lung sped recovery up.
            float healthyIntake = OrganSimulation.EffectiveOrganFunction(100f, pools.BloodVolumeRatio) / 100f
                * HealthConstants.BaseOxygenDemand;
            float heartDelivery = HeartDelivery(organs, pools.BloodVolumeRatio);
            float oxyDelta = OxyDelta(
                healthyIntake - heartDelivery - HealthConstants.BaseOxygenDemand,
                atmosphereO2,
                StoredLungFunction01(organs));

            // Hemorrhagic hypoxia scales continuously with blood lost — shock before empty.
            oxyDelta += (1f - pools.BloodVolumeRatio) * HealthConstants.LowBloodOxyDebtGainScale;

            float toxinDelta = toxinIntake - (toxinRecoveryStopped ? 0f : LiverClearance(organs, pools.BloodVolumeRatio));

            return new SystemicPools
            {
                BloodVolumeRatio = Clamp01(pools.BloodVolumeRatio + bloodDelta),
                OxyDebt = Math.Max(0f, pools.OxyDebt + oxyDelta),
                ToxinConcentration = Math.Max(0f, pools.ToxinConcentration + toxinDelta),
            };
        }

        public static WoundSeverity SeverityFromBrute(float brute)
        {
            if (brute >= HealthConstants.DisabledThreshold) return WoundSeverity.Disabled;
            if (brute >= HealthConstants.SevereThreshold) return WoundSeverity.Severe;
            if (brute >= HealthConstants.WoundThreshold) return WoundSeverity.Wound;
            if (brute >= HealthConstants.BruisedThreshold) return WoundSeverity.Bruised;
            return WoundSeverity.None;
        }

        public static WoundSeverity SeverityFromBurn(float burn)
        {
            if (burn >= HealthConstants.BurnDisabledThreshold) return WoundSeverity.Disabled;
            if (burn >= HealthConstants.BurnSevereThreshold) return WoundSeverity.Severe;
            if (burn >= HealthConstants.BurnWoundThreshold) return WoundSeverity.Wound;
            return WoundSeverity.None;
        }

        public static WoundSeverity ResolveZoneSeverity(float brute, float burn)
        {
            WoundSeverity bruteSeverity = SeverityFromBrute(brute);
            WoundSeverity burnSeverity = SeverityFromBurn(burn);
            return (WoundSeverity)Math.Max((int)bruteSeverity, (int)burnSeverity);
        }

        public static float BleedingRateForSeverity(WoundSeverity severity)
        {
            return severity switch
            {
                WoundSeverity.Wound => 0.5f,
                WoundSeverity.Severe => 1f,
                WoundSeverity.Disabled => 1.5f,
                WoundSeverity.Severed => 2f,
                _ => 0f,
            };
        }

        public static bool IsSeverableZone(BodyZone zone)
        {
            return zone is BodyZone.Head
                or BodyZone.LeftArm
                or BodyZone.RightArm
                or BodyZone.LeftLeg
                or BodyZone.RightLeg;
        }

        public static void ApplySeverance(ref ZoneDamageState state)
        {
            state.IsSevered = true;
            state.Severity = WoundSeverity.Severed;
            state.IsDisabled = true;
            state.BleedingRate = BleedingRateForSeverity(WoundSeverity.Severed);
        }

        /// <summary>Severity and disabled from damage, with no limb weighting (a torso zone).</summary>
        public static void RefreshZoneDerivedState(ref ZoneDamageState state)
        {
            RefreshZoneDerivedState(ref state, isLimb: false);
        }

        /// <summary>
        /// Severity and disabled from damage. On a limb, blunt brute counts extra toward severity (health.md §5,
        /// "breaks a limb"). Clears the brute mix once the zone's brute is healed away.
        /// </summary>
        public static void RefreshZoneDerivedState(ref ZoneDamageState state, BodyZone zone)
        {
            RefreshZoneDerivedState(ref state, OrganSimulation.IsLimbZone(zone));
        }

        private static void RefreshZoneDerivedState(ref ZoneDamageState state, bool isLimb)
        {
            if (state.Brute <= 0f)
            {
                state.SlashShare = 0f;
                state.BluntShare = 0f;
            }

            if (state.IsSevered)
            {
                state.Severity = WoundSeverity.Severed;
                state.IsDisabled = true;
                return;
            }

            state.Severity = ResolveZoneSeverity(SeverityBrute(state, isLimb), state.Burn);
            state.IsDisabled = state.Severity >= WoundSeverity.Disabled;
        }

        /// <summary>The brute that decides a zone's severity: on a limb, its blunt share weighs 15 % more.</summary>
        public static float SeverityBrute(ZoneDamageState state, BodyZone zone)
        {
            return SeverityBrute(state, OrganSimulation.IsLimbZone(zone));
        }

        private static float SeverityBrute(ZoneDamageState state, bool isLimb)
        {
            return isLimb
                ? state.Brute * (1f + HealthConstants.BluntLimbSeverityBonus * state.BluntShare)
                : state.Brute;
        }

        /// <summary>
        /// Re-derives a zone's bleed rate from its severity. When brute decides the tier, the brute mix scales it
        /// (<see cref="ZoneDamageState.BleedBias"/>); a burn-led tier bleeds at the plain rate. Severed zones keep theirs.
        /// </summary>
        public static void RefreshBleeding(ref ZoneDamageState state, BodyZone zone)
        {
            if (state.IsSevered)
            {
                return;
            }

            float rate = BleedingRateForSeverity(state.Severity);
            bool bruteDecides = SeverityFromBrute(SeverityBrute(state, zone)) >= SeverityFromBurn(state.Burn);
            state.BleedingRate = bruteDecides ? rate * state.BleedBias : rate;
        }

        /// <summary>
        /// Folds a brute hit of one subtype into the zone's brute mix, weighted by brute, then adds the brute.
        /// </summary>
        public static void AddBrute(ref ZoneDamageState state, float brute, BruteType bruteType)
        {
            if (brute <= 0f)
            {
                return;
            }

            float total = state.Brute + brute;
            float slash = bruteType == BruteType.Slash ? brute : 0f;
            float blunt = bruteType == BruteType.Blunt ? brute : 0f;
            state.SlashShare = (state.SlashShare * state.Brute + slash) / total;
            state.BluntShare = (state.BluntShare * state.Brute + blunt) / total;
            state.Brute = total;
        }

        public static bool IsSystemicallyCritical(SystemicPools pools)
        {
            return pools.BloodVolumeRatio <= HealthConstants.CriticalBloodVolumeRatio
                || pools.OxyDebt >= HealthConstants.CriticalOxyDebt
                || pools.ToxinConcentration >= HealthConstants.CriticalToxinConcentration;
        }

        public static bool IsBrainCriticallyLow(float brainFunctionPercent)
        {
            return brainFunctionPercent <= HealthConstants.CriticalBrainFunctionPercent;
        }

        public static bool IsBrainDead(float brainFunctionPercent)
        {
            return brainFunctionPercent <= 0f;
        }

        public static bool IsCardiacArrest(float heartFunctionPercent)
        {
            return heartFunctionPercent <= 0f;
        }

        public static bool IsConscious(float brainFunctionPercent)
        {
            return brainFunctionPercent > HealthConstants.ConsciousnessBrainFunctionPercent;
        }

        public static HealthCriticalFlags BuildCriticalFlags(SystemicPools pools, float brainEffectiveFunctionPercent, float shock = 0f)
        {
            HealthCriticalFlags flags = HealthCriticalFlags.None;

            if (pools.BloodVolumeRatio <= HealthConstants.CriticalBloodVolumeRatio)
            {
                flags |= HealthCriticalFlags.LowBlood;
            }

            if (pools.OxyDebt >= HealthConstants.CriticalOxyDebt)
            {
                flags |= HealthCriticalFlags.HighOxyDebt;
            }

            if (pools.ToxinConcentration >= HealthConstants.CriticalToxinConcentration)
            {
                flags |= HealthCriticalFlags.HighToxin;
            }

            if (IsBrainCriticallyLow(brainEffectiveFunctionPercent))
            {
                flags |= HealthCriticalFlags.LowBrain;
            }

            if (ShockSimulation.IsCritical(shock))
            {
                flags |= HealthCriticalFlags.HighShock;
            }

            return flags;
        }

        public static HealthState EvaluateHealthState(
            SystemicPools pools,
            IReadOnlyList<OrganState> organs)
        {
            return EvaluateHealthState(pools, organs, null, 0f, HealthState.Healthy);
        }

        /// <summary>
        /// Dead, CardiacArrest, Critical (systemic, brain or shock), Downed (shock or no usable leg), Healthy — first
        /// match wins. <paramref name="previous"/> gives Downed its hysteresis (health.md §4).
        /// </summary>
        public static HealthState EvaluateHealthState(
            SystemicPools pools,
            IReadOnlyList<OrganState> organs,
            IReadOnlyList<ZoneDamageState> zones,
            float shock,
            HealthState previous)
        {
            float bloodVolume = pools.BloodVolumeRatio;
            float brainStored = OrganSimulation.GetStoredOrganFunction(organs, OrganType.Brain);
            float heartStored = OrganSimulation.GetStoredOrganFunction(organs, OrganType.Heart);
            float brainEffective = GetOrganFunction(organs, OrganType.Brain, bloodVolume);

            if (IsBrainDead(brainStored))
            {
                return HealthState.Dead;
            }

            if (IsCardiacArrest(heartStored))
            {
                return HealthState.CardiacArrest;
            }

            if (IsSystemicallyCritical(pools) || IsBrainCriticallyLow(brainEffective) || ShockSimulation.IsCritical(shock))
            {
                return HealthState.Critical;
            }

            // A body coming out of Critical is still at least as hurt as Downed, so it keeps Downed's lower stand line.
            bool wasDown = previous is HealthState.Downed or HealthState.Critical;
            if (ShockSimulation.IsDowned(shock, ShockSimulation.HasUsableLeg(zones), wasDown))
            {
                return HealthState.Downed;
            }

            return HealthState.Healthy;
        }

        public static HealthSnapshot BuildSnapshot(
            SystemicPools pools,
            IReadOnlyList<ZoneDamageState> zones,
            IReadOnlyList<OrganState> organs)
        {
            return BuildSnapshot(pools, zones, organs, ShockState.None, HealthState.Healthy);
        }

        public static HealthSnapshot BuildSnapshot(
            SystemicPools pools,
            IReadOnlyList<ZoneDamageState> zones,
            IReadOnlyList<OrganState> organs,
            ShockState shock,
            HealthState previous)
        {
            float worstBrute = 0f;
            float worstBurn = 0f;
            bool bleeding = false;
            int bleedingMask = 0;
            int severedMask = 0;
            int disabledMask = 0;
            int bleedingRatePacked = 0;
            int zoneBurnPacked = 0;
            float totalBleedingRate = 0f;

            for (int i = 0; i < zones.Count; i++)
            {
                worstBrute = Math.Max(worstBrute, zones[i].Brute);
                worstBurn = Math.Max(worstBurn, zones[i].Burn);
                zoneBurnPacked |= HealthSnapshot.PackZoneBurn(zones[i].Burn) << (i * HealthSnapshot.ZoneBurnBits);
                float zoneBleed = zones[i].BleedingRate;
                if (zoneBleed > 0f)
                {
                    bleeding = true;
                    bleedingMask |= 1 << i;
                    totalBleedingRate += zoneBleed;
                }

                if (i < HealthConstants.ZoneCount)
                {
                    bleedingRatePacked |= HealthSnapshot.PackBleedingRate(zoneBleed) << (i * HealthSnapshot.BleedingRateBits);
                }

                if (zones[i].IsSevered)
                {
                    severedMask |= 1 << i;
                }

                if (OrganSimulation.IsLimbZone((BodyZone)i) && OrganSimulation.IsLimbFunctionallyDisabled(zones[i]))
                {
                    disabledMask |= 1 << i;
                }
            }

            float brainStored = OrganSimulation.GetStoredOrganFunction(organs, OrganType.Brain);
            float heartStored = OrganSimulation.GetStoredOrganFunction(organs, OrganType.Heart);
            float brainEffective = GetOrganFunction(organs, OrganType.Brain, pools.BloodVolumeRatio);
            HealthState state = EvaluateHealthState(pools, organs, zones, shock.Shock, previous);
            bool canAct = state != HealthState.Dead && state != HealthState.Critical
                && IsConscious(brainEffective) && !IsCardiacArrest(heartStored);
            bool faint = IsFaintFromBloodLoss(pools.BloodVolumeRatio);

            return new HealthSnapshot
            {
                State = state,
                Pools = pools,
                WorstZoneBrute = worstBrute,
                WorstZoneBurn = worstBurn,
                IsBleeding = bleeding,
                IsConscious = IsConscious(brainEffective),
                IsCardiacArrest = IsCardiacArrest(heartStored),
                BleedingZoneMask = bleedingMask,
                SeveredZoneMask = severedMask,
                BleedingRatePacked = bleedingRatePacked,
                ZoneBurnPacked = zoneBurnPacked,
                TotalBleedingRate = totalBleedingRate,
                BrainFunctionPercent = OrganState.SentPercent(brainStored),
                HeartFunctionPercent = OrganState.SentPercent(heartStored),
                LungFunction01 = OrganState.SentPercent(StoredLungFunction01(organs) * 100f) / 100f,
                MovementSpeedMultiplier = !canAct ? 0f
                    : state == HealthState.Downed ? HealthConstants.DownedCrawlSpeedMultiplier
                    : OrganSimulation.ComputeMovementSpeedMultiplier(zones) * WholeBodySpeedCap(shock.Shock, faint),
                CanSprint = canAct && state != HealthState.Downed && !faint,
                DisabledZoneMask = disabledMask,
                HeadTraumaBlur = HeadTraumaBlur(zones),
                CanUseArms = canAct && OrganSimulation.CanUseArms(zones),
                CriticalFlags = BuildCriticalFlags(pools, brainEffective, shock.Shock),
                CanDefibrillate = IsCardiacArrest(heartStored) && brainStored > 0f,
                Environment = HealthEnvironmentState.SafeDefault,
                Shock = shock.Shock,
                IncomingPain = shock.IncomingPain,
            };
        }

        /// <summary>Below <see cref="HealthConstants.BloodFaintRatio"/>: faint, slower, no sprint (plan decision 8).</summary>
        public static bool IsFaintFromBloodLoss(float bloodVolumeRatio)
        {
            return bloodVolumeRatio < HealthConstants.BloodFaintRatio;
        }

        /// <summary>
        /// The whole-body speed cap on top of the limb factor: the lower of the shock stumble and the faint cap, so the
        /// two never stack (plan decision 9).
        /// </summary>
        public static float WholeBodySpeedCap(float shock, bool faint)
        {
            float stumble = shock >= HealthConstants.ShockWarningThreshold ? HealthConstants.ShockStumbleSpeedMultiplier : 1f;
            return Math.Min(stumble, faint ? HealthConstants.BloodFaintSpeedCap : 1f);
        }

        /// <summary>The few seconds after being helped up: slower, and no sprint.</summary>
        public static HealthSnapshot ApplyUnsteady(HealthSnapshot snapshot, bool unsteady)
        {
            snapshot.IsUnsteady = unsteady && snapshot.State == HealthState.Healthy;
            if (snapshot.IsUnsteady)
            {
                snapshot.MovementSpeedMultiplier *= HealthConstants.UnsteadySpeedMultiplier;
                snapshot.CanSprint = false;
            }

            return snapshot;
        }

        public static float HeadTraumaBlur(IReadOnlyList<ZoneDamageState> zones)
        {
            if (zones == null || zones.Count <= (int)BodyZone.Head)
            {
                return 0f;
            }

            return zones[(int)BodyZone.Head].Severity switch
            {
                WoundSeverity.Severe => HealthConstants.HeadSevereBlur,
                >= WoundSeverity.Disabled => HealthConstants.HeadDisabledBlur,
                _ => 0f,
            };
        }

        /// <summary>
        /// Lands damage that already got past armor on one zone: severity, disabled and bleeding follow it.
        /// Returns the severity before the hit, for the tier spikes in <see cref="ShockSimulation.HitPain"/>.
        /// </summary>
        public static WoundSeverity ApplyZoneHit(ref ZoneDamageState state, BodyZone zone, float brute, float burn, BruteType bruteType)
        {
            WoundSeverity before = state.Severity;
            AddBrute(ref state, brute, bruteType);
            state.Burn += burn;
            RefreshZoneDerivedState(ref state, zone);
            RefreshBleeding(ref state, zone);
            return before;
        }

        /// <summary>
        /// The arm whose hand drops what it holds after one hit, as a <see cref="BodyZone"/> bit mask (health.md §5;
        /// plan decision 24): a brute hit that takes an arm from below Severe into Severe or worse, with brute deciding
        /// the tier. Burn never does, and a Downed body keeps what it holds (health.md §4).
        /// </summary>
        public static int ArmDropMask(BodyZone zone, WoundSeverity before, ZoneDamageState after, bool downed)
        {
            if (downed
                || (zone != BodyZone.LeftArm && zone != BodyZone.RightArm)
                || before >= WoundSeverity.Severe
                || after.Severity < WoundSeverity.Severe
                || SeverityFromBrute(SeverityBrute(after, zone)) < WoundSeverity.Severe)
            {
                return 0;
            }

            return 1 << (int)zone;
        }

        /// <summary>
        /// The arms whose hands drop what they hold as <paramref name="before"/> becomes <paramref name="after"/>: a
        /// newly severed arm always, plus the drop from <paramref name="hit"/> if one just landed. An arm turning
        /// Disabled drops nothing by itself, so burn and a Downed body keep the item (health.md §5).
        /// </summary>
        public static int HeldItemDropMask(
            HealthSnapshot before,
            HealthSnapshot after,
            (BodyZone Zone, WoundSeverity Before, ZoneDamageState After)? hit)
        {
            int mask = after.SeveredZoneMask & ~before.SeveredZoneMask;
            if (hit is { } h)
            {
                mask |= ArmDropMask(h.Zone, h.Before, h.After, after.IsDowned);
            }

            return mask;
        }

        public static DefibrillatorOutcome ApplyDefibrillation(
            BodyZone zone,
            List<OrganState> organs,
            ZoneDamageState[] zones,
            out float burnApplied)
        {
            burnApplied = 0f;

            if (zone != BodyZone.Chest)
            {
                return DefibrillatorOutcome.WrongZone;
            }

            float brainFunction = OrganSimulation.GetStoredOrganFunction(organs, OrganType.Brain);
            if (brainFunction <= 0f)
            {
                return DefibrillatorOutcome.NoResponse;
            }

            float heartFunction = OrganSimulation.GetStoredOrganFunction(organs, OrganType.Heart);
            if (heartFunction <= 0f)
            {
                OrganSimulation.SetOrganFunction(organs, OrganType.Heart, HealthConstants.DefibrillatorHeartRestorePercent);
                return DefibrillatorOutcome.Success;
            }

            burnApplied = HealthConstants.DefibrillatorMisshockBurnDamage;
            int chestIndex = (int)BodyZone.Chest;
            ZoneDamageState chest = zones[chestIndex];
            chest.Burn += burnApplied;
            chest.Severity = ResolveZoneSeverity(chest.Brute, chest.Burn);
            zones[chestIndex] = chest;
            return DefibrillatorOutcome.UnnecessaryShock;
        }

        /// <summary>
        /// Adds <paramref name="bloodRestore"/> of a healthy body's blood; with less <paramref name="bloodCapacity"/>
        /// (see <see cref="BloodCapacity"/>) that fills a bigger share.
        /// </summary>
        public static SystemicPools ApplyBloodTransfusion(SystemicPools pools, float bloodRestore, float bloodCapacity = 1f)
        {
            return new SystemicPools
            {
                BloodVolumeRatio = Clamp01(pools.BloodVolumeRatio + bloodRestore / bloodCapacity),
                OxyDebt = pools.OxyDebt,
                ToxinConcentration = pools.ToxinConcentration,
            };
        }

        public static SystemicPools ApplyOxyRelief(SystemicPools pools, float oxyRelief)
        {
            return new SystemicPools
            {
                BloodVolumeRatio = pools.BloodVolumeRatio,
                OxyDebt = Math.Max(0f, pools.OxyDebt - oxyRelief),
                ToxinConcentration = pools.ToxinConcentration,
            };
        }

        public static SystemicPools ApplyOxyDebt(SystemicPools pools, float oxyDebtGain)
        {
            return new SystemicPools
            {
                BloodVolumeRatio = pools.BloodVolumeRatio,
                OxyDebt = Math.Max(0f, pools.OxyDebt + Math.Max(0f, oxyDebtGain)),
                ToxinConcentration = pools.ToxinConcentration,
            };
        }

        public static SystemicPools ApplyAntitoxin(SystemicPools pools, float toxinReduction)
        {
            return new SystemicPools
            {
                BloodVolumeRatio = pools.BloodVolumeRatio,
                OxyDebt = pools.OxyDebt,
                ToxinConcentration = Math.Max(0f, pools.ToxinConcentration - toxinReduction),
            };
        }

        /// <summary>
        /// <paramref name="pools"/> with one pool set outright: blood clamped to 0–1, oxygen debt and toxin to 0 and up.
        /// Testing and admin tools (the <c>blood</c> command, the admin inspector); the simulation only moves pools by deltas.
        /// </summary>
        public static SystemicPools WithPool(SystemicPools pools, SystemicPool pool, float value)
        {
            switch (pool)
            {
                case SystemicPool.Blood:
                    pools.BloodVolumeRatio = Clamp01(value);
                    break;
                case SystemicPool.OxyDebt:
                    pools.OxyDebt = Math.Max(0f, value);
                    break;
                case SystemicPool.Toxin:
                    pools.ToxinConcentration = Math.Max(0f, value);
                    break;
            }

            return pools;
        }

        private static float Clamp01(float value) => Math.Clamp(value, 0f, 1f);
    }
}
