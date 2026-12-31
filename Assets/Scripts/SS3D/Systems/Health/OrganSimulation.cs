using System;
using System.Collections.Generic;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Organ function math — zone-to-organ damage, perfusion, and limb capability.
    /// </summary>
    public static class OrganSimulation
    {
        public static void ApplyZoneDamageToOrgans(
            BodyZone zone,
            float brute,
            float burn,
            IList<OrganState> organs,
            HitSide side = HitSide.Center)
        {
            switch (zone)
            {
                case BodyZone.Head:
                    ApplyOrganDamage(organs, OrganType.Brain, brute * HealthConstants.HeadBruteToBrainDamageScale + burn * HealthConstants.HeadBurnToBrainDamageScale);
                    break;
                case BodyZone.Chest:
                case BodyZone.Groin:
                    ApplyOrganDamage(organs, OrganType.Heart, brute * HealthConstants.ChestBruteToHeartDamageScale);
                    float lungDamage = brute * HealthConstants.ChestBruteToLungDamageScale;
                    ApplyOrganDamage(organs, OrganType.LeftLung, lungDamage * LungSideScale(OrganType.LeftLung, side));
                    ApplyOrganDamage(organs, OrganType.RightLung, lungDamage * LungSideScale(OrganType.RightLung, side));
                    ApplyOrganDamage(organs, OrganType.Liver, brute * HealthConstants.ChestBruteToLiverDamageScale);
                    break;
            }
        }

        /// <summary>
        /// Share of a chest or groin hit's lung damage this lung takes: the lung on the hit's side
        /// <see cref="HealthConstants.SameSideLungDamageScale"/>, the other
        /// <see cref="HealthConstants.OppositeSideLungDamageScale"/>, both 1 for a centred hit. The total is unchanged.
        /// </summary>
        public static float LungSideScale(OrganType lung, HitSide side)
        {
            if (side == HitSide.Center)
            {
                return 1f;
            }

            bool sameSide = (lung == OrganType.LeftLung && side == HitSide.Left)
                || (lung == OrganType.RightLung && side == HitSide.Right);
            return sameSide ? HealthConstants.SameSideLungDamageScale : HealthConstants.OppositeSideLungDamageScale;
        }

        /// <summary>Whether a body in <paramref name="state"/> mends its hurt organs: alive and not Critical (health.md §3).</summary>
        public static bool MendsIn(HealthState state) => state is HealthState.Healthy or HealthState.Downed;

        /// <param name="held">Epinephrine holds the body: while its heart still beats, being critical wears down neither heart nor brain.</param>
        /// <param name="mends">Its hurt organs mend (<see cref="Recover"/>), as <see cref="MendsIn"/> says of the body's state.</param>
        public static void TickOrganFunction(SystemicPools pools, List<OrganState> organs, bool held = false, bool mends = false)
        {
            if (mends)
            {
                Recover(organs);
            }

            if (held && GetStoredOrganFunction(organs, OrganType.Heart) > 0f)
            {
                UpdateCriticalFlags(organs);
                return;
            }

            if (pools.OxyDebt >= HealthConstants.CriticalOxyDebt)
            {
                ApplyOrganDamage(organs, OrganType.Heart, HealthConstants.CriticalOxyHeartDrainPerTick);
            }

            if (pools.BloodVolumeRatio <= HealthConstants.CriticalBloodVolumeRatio)
            {
                ApplyOrganDamage(organs, OrganType.Heart, HealthConstants.CriticalBloodHeartDrainPerTick);
            }

            if (pools.ToxinConcentration >= HealthConstants.CriticalToxinConcentration)
            {
                ApplyOrganDamage(organs, OrganType.Heart, HealthConstants.CriticalToxinHeartDrainPerTick);
            }

            float heartFunction = GetStoredOrganFunction(organs, OrganType.Heart);

            if (heartFunction <= 0f)
            {
                ApplyOrganDamage(organs, OrganType.Brain, HealthConstants.CardiacArrestBrainDrainPerTick);
            }

            if (pools.OxyDebt >= HealthConstants.CriticalOxyDebt)
            {
                ApplyOrganDamage(organs, OrganType.Brain, HealthConstants.CriticalOxyBrainDrainPerTick);
            }

            UpdateCriticalFlags(organs);
        }

        /// <summary>
        /// A tick of a hurt heart, lung or liver mending by itself (health.md §3). One that has stopped stays stopped, and the brain
        /// takes mannitol.
        /// </summary>
        public static void Recover(IList<OrganState> organs)
        {
            for (int i = 0; i < organs.Count; i++)
            {
                OrganState organ = organs[i];
                if (organ.Type != OrganType.Brain && organ.FunctionPercent is > 0f and < 100f)
                {
                    organ.FunctionPercent = Math.Min(100f, organ.FunctionPercent + HealthConstants.OrganRecoveryPerTick);
                    organ.IsCritical = organ.FunctionPercent <= HealthConstants.CriticalOrganFunctionPercent;
                    organs[i] = organ;
                }
            }
        }

        /// <summary>
        /// Direct lung barotrauma from pressure extremes (not zone-mapped chest burn). It stops at
        /// <see cref="HealthConstants.EnvironmentLungFunctionFloorPercent"/> average, so a rescued body still
        /// recovers in clean air; only weapons take the lungs lower.
        /// </summary>
        public static void ApplyLungDamage(IList<OrganState> organs, float damage)
        {
            // Equal damage on both lungs lowers their average by the same amount. Neither lung clamps at 0 first:
            // the two differ by at most 100, so the smaller one is never below (average − 50) ≥ the damage allowed.
            float lungTotal = 0f;
            for (int i = 0; i < organs.Count; i++)
            {
                if (organs[i].Type is OrganType.LeftLung or OrganType.RightLung)
                {
                    lungTotal += organs[i].FunctionPercent;
                }
            }

            float average = lungTotal * 0.5f;
            damage = Math.Min(damage, average - HealthConstants.EnvironmentLungFunctionFloorPercent);
            if (damage <= 0f)
            {
                return;
            }

            ApplyOrganDamage(organs, OrganType.LeftLung, damage);
            ApplyOrganDamage(organs, OrganType.RightLung, damage);
            UpdateCriticalFlags(organs);
        }

        public static void SetOrganFunction(IList<OrganState> organs, OrganType type, float functionPercent)
        {
            functionPercent = Math.Clamp(functionPercent, 0f, 100f);

            for (int i = 0; i < organs.Count; i++)
            {
                if (organs[i].Type != type)
                {
                    continue;
                }

                OrganState organ = organs[i];
                organ.FunctionPercent = functionPercent;
                organs[i] = organ;
                UpdateCriticalFlags(organs);
                return;
            }

            organs.Add(new OrganState
            {
                Type = type,
                FunctionPercent = functionPercent,
                IsCritical = functionPercent <= HealthConstants.CriticalOrganFunctionPercent,
            });
        }

        public static float EffectiveOrganFunction(float storedFunctionPercent, float bloodVolumeRatio)
        {
            float perfusion = Math.Clamp(
                HealthConstants.OrganPerfusionBloodFloor + bloodVolumeRatio * (1f - HealthConstants.OrganPerfusionBloodFloor),
                HealthConstants.OrganPerfusionBloodFloor,
                1f);
            return storedFunctionPercent * perfusion;
        }

        public static float ComputeMovementSpeedMultiplier(IReadOnlyList<ZoneDamageState> zones)
        {
            float leftLeg = LimbMovementFactor(zones[(int)BodyZone.LeftLeg]);
            float rightLeg = LimbMovementFactor(zones[(int)BodyZone.RightLeg]);
            return Math.Min(leftLeg, rightLeg);
        }

        public static bool CanUseArms(IReadOnlyList<ZoneDamageState> zones)
        {
            bool leftDisabled = IsLimbFunctionallyDisabled(zones[(int)BodyZone.LeftArm]);
            bool rightDisabled = IsLimbFunctionallyDisabled(zones[(int)BodyZone.RightArm]);
            return !(leftDisabled && rightDisabled);
        }

        public static bool IsLimbZone(BodyZone zone)
        {
            return zone is BodyZone.LeftArm or BodyZone.RightArm or BodyZone.LeftLeg or BodyZone.RightLeg;
        }

        public static bool IsLimbFunctionallyDisabled(ZoneDamageState zone)
        {
            return zone.IsSevered || (zone.IsDisabled && !zone.IsSplinted);
        }

        public static float GetStoredOrganFunction(IReadOnlyList<OrganState> organs, OrganType type)
        {
            // Indexed: health reads organs several times per body per tick, and foreach over the interface boxes.
            for (int i = 0; i < organs.Count; i++)
            {
                if (organs[i].Type == type)
                {
                    return organs[i].FunctionPercent;
                }
            }

            return 100f;
        }

        public static void EnsureDefaultOrgans(IList<OrganState> organs)
        {
            EnsureOrgan(organs, OrganType.Brain);
            EnsureOrgan(organs, OrganType.Heart);
            EnsureOrgan(organs, OrganType.LeftLung);
            EnsureOrgan(organs, OrganType.RightLung);
            EnsureOrgan(organs, OrganType.Liver);
        }

        private static void EnsureOrgan(IList<OrganState> organs, OrganType type)
        {
            for (int i = 0; i < organs.Count; i++)
            {
                if (organs[i].Type == type)
                {
                    return;
                }
            }

            organs.Add(OrganState.Default(type));
        }

        private static void ApplyOrganDamage(IList<OrganState> organs, OrganType type, float damage)
        {
            if (damage <= 0f)
            {
                return;
            }

            for (int i = 0; i < organs.Count; i++)
            {
                if (organs[i].Type != type)
                {
                    continue;
                }

                OrganState organ = organs[i];
                organ.FunctionPercent = Math.Max(0f, organ.FunctionPercent - damage);
                organs[i] = organ;
                return;
            }

            organs.Add(new OrganState
            {
                Type = type,
                FunctionPercent = Math.Max(0f, 100f - damage),
                IsCritical = false,
            });
        }

        /// <summary>How much of the body's speed a leg as hurt as <paramref name="zone"/> leaves.</summary>
        public static float LimbMovementFactor(ZoneDamageState zone)
        {
            if (zone.IsSevered || zone.IsDisabled)
            {
                return zone.IsSevered || !zone.IsSplinted
                    ? HealthConstants.LimbDisabledMovementMultiplier
                    : HealthConstants.LimbSevereMovementMultiplier;
            }

            if (zone.Severity >= WoundSeverity.Severe)
            {
                return HealthConstants.LimbSevereMovementMultiplier;
            }

            if (zone.Severity >= WoundSeverity.Wound)
            {
                return HealthConstants.LimbWoundMovementMultiplier;
            }

            return 1f;
        }

        private static void UpdateCriticalFlags(IList<OrganState> organs)
        {
            for (int i = 0; i < organs.Count; i++)
            {
                OrganState organ = organs[i];
                organ.IsCritical = organ.FunctionPercent <= HealthConstants.CriticalOrganFunctionPercent;
                organs[i] = organ;
            }
        }
    }
}
