namespace SS3D.Systems.Health
{
    public static class HealthConstants
    {
        public const int ZoneCount = 7;

        public const float TickIntervalSeconds = 1f;

        // Systemic thresholds (normalized 0–1 unless noted).
        public const float CriticalBloodVolumeRatio = 0.40f;
        public const float CriticalOxyDebt = 0.75f;
        public const float CriticalToxinConcentration = 0.75f;
        public const float CriticalBrainFunctionPercent = 30f;

        // Blood bands above Critical (health.md §2; plan health-gitbook-parity decisions 8, 9).
        /// <summary>Below this blood ratio: tunnel vision and "light-headed".</summary>
        public const float BloodLightHeadedRatio = 0.8f;
        /// <summary>Below this blood ratio: "faint and cold", no sprint, speed capped at <see cref="BloodFaintSpeedCap"/>.</summary>
        public const float BloodFaintRatio = 0.6f;
        /// <summary>Speed cap below <see cref="BloodFaintRatio"/>; shares the shock stumble's slot, so the two don't stack.</summary>
        public const float BloodFaintSpeedCap = 0.85f;
        /// <summary>Share of blood capacity a severed arm takes with it (GitBook Body parts volume).</summary>
        public const float SeveredArmBloodCapacityShare = 0.05f;
        /// <summary>Share of blood capacity a severed leg takes with it.</summary>
        public const float SeveredLegBloodCapacityShare = 0.16f;

        public const float ConsciousnessBrainFunctionPercent = 10f;

        // Pool dynamics per 1 Hz tick.
        // Bleed drain (~2× slower than early Phase 1): untreated single-zone targets —
        // Wound (0.5) ~2:00 to critical / ~3:20 empty; Severe (1.0) ~1:00 / ~1:40;
        // Disabled (1.5) ~40s / ~1:07; Severed (2.0) ~30s / ~50s.
        // Drain and transfusion are fixed amounts of a healthy body's blood, divided by the blood capacity left
        // (HealthSimulation.BloodCapacity), so an amputee drains and fills faster: a severed leg reaches
        // critical in ~25 s, a severed arm in ~29 s.
        // Oxy gain is tuned to the slower bleed: hypoxia starts ~60–70% blood remaining,
        // oxy critical lands after blood critical (not before), then heart failure opens a
        // ~15–30 s defib window (arrest brain drain) before brain death.
        public const float BleedingBloodDrainScale = 0.010f;

        /// <summary>Litres a whole body holds: what it bleeds is that share of them, on the floor too.</summary>
        public const float BodyBloodLitres = 5f;
        public const float LowBloodOxyDebtGainScale = 0.035f;
        public const float BaseOxygenDemand = 0.012f;
        public const float BloodDeliveryVolumeExponent = 1.75f;
        public const float BaseToxinIntake = 0f;
        public const float LiverClearanceRate = 0.02f;
        public const float RenalClearanceFactor = 0.5f;

        // Environment → health (turf exposure). Breathability uses O₂ partial pressure
        // (mole fraction × pressure), not raw mole fraction — station air ~20 kPa PO₂.
        // Comfortable ≥18 kPa → full breath; unbreathable ≤6 kPa → zero (hypoxia onset ~16).
        public const float OxygenPartialPressureComfortableKpa = 18f;
        public const float OxygenPartialPressureHypoxiaOnsetKpa = 16f;
        public const float OxygenPartialPressureCriticalKpa = 10f;
        public const float OxygenPartialPressureUnbreathableKpa = 6f;
        /// <summary>Systemic LowOxygen alert Warning starts here — ignore micro-debt flicker.</summary>
        public const float LowOxygenAlertSoftStart = 0.05f;
        public const float BreathOxygenMolesPerTick = 0.05f;
        /// <summary>Tank share at which the low-tank alert warns, then turns critical (armor.md §6).</summary>
        public const float TankLowFill = 0.25f;
        public const float TankCriticalFill = 0.1f;

        /// <summary>World speed scale while magboots hold (armor.md §3).</summary>
        public const float MagbootSpeedFactor = 0.6f;

        /// <summary>
        /// World speed scale in a hardsuit (armor.md §3): /tg/'s <c>slowdown</c> 1, on the scale that makes its magboots' 2
        /// <see cref="MagbootSpeedFactor"/>.
        /// </summary>
        public const float HardsuitSpeedFactor = 0.8f;

        /// <summary>World speed scale in the medical hardsuit, /tg/'s <c>slowdown</c> 0.5.</summary>
        public const float LightHardsuitSpeedFactor = 0.9f;

        /// <summary>Moles of air one breath draws a tick (Decision 78); station air's fifth of it is the O₂ breath.</summary>
        public const float BreathAirMolesPerTick = 0.25f;
        public const float ColdWarningTemperatureKelvin = 273.15f;
        public const float ColdDamageTemperatureKelvin = 260f;
        public const float FreezingTemperatureKelvin = 240f;
        // Per-zone ambient burn (applied to all seven zones). Slower than the old
        // chest-only dump so whole-body heat/cold cooks over time, not instantly.
        public const float HotDamageBurnPerKelvin = 0.012f;
        public const float ColdDamageBurnPerKelvin = 0.01f;
        public const float FireBurnPerIntensity = 0.75f;
        public const float MaxEnvironmentalBurnPerZonePerTick = 2.5f;
        /// <summary>Below this the air is too thin to survive unprotected, so low pressure reads as critical.</summary>
        public const float LowPressureCriticalKpa = 20f;

        // Pressure extremes → lung barotrauma (function % drain per lung per tick).
        // Distinct from hypoxia (breathability / oxy debt) and from zone burn.
        public const float VacuumLungDamagePerTick = 4f;
        public const float LowPressureLungDamagePerKpa = 0.1f;
        public const float HighPressureLungDamagePerKpa = 0.08f;
        public const float MaxPressureLungDamagePerTick = 6f;
        /// <summary>
        /// Pressure stops damaging the lungs at this average function. A rescued body still recovers oxy (at half the
        /// healthy rate) and stays below the breathing cue's start; only weapons take the lungs lower.
        /// </summary>
        public const float EnvironmentLungFunctionFloorPercent = 75f;

        /// <summary>Average lung function with one lung gone: below it the breathing cue and examine turn to struggling.</summary>
        public const float OneLungFunction = 0.5f;

        public const float GroinTorsoBandFraction = 0.35f;

        // Wound severity thresholds (brute damage per zone).
        public const float BruisedThreshold = 10f;
        public const float WoundThreshold = 25f;
        public const float SevereThreshold = 50f;
        public const float DisabledThreshold = 75f;
        // Wound severity thresholds (burn damage per zone).
        public const float BurnWoundThreshold = 25f;
        public const float BurnSevereThreshold = 50f;
        public const float BurnDisabledThreshold = 75f;

        // Brute subtypes (health-gitbook-parity plan, decisions 17–18). Piercing is the 1.0 baseline.
        public const float SlashBleedMultiplier = 1.5f;
        public const float BluntBleedMultiplier = 0.5f;
        /// <summary>Extra weight blunt brute carries toward a limb's severity: a club breaks a limb sooner.</summary>
        public const float BluntLimbSeverityBonus = 0.15f;

        // On-hit blood spray (WoundVfx ObserversRpc). Intensity 1 at WoundThreshold brute.
        public const float BloodSprayMinBrute = 1f;
        public const float BloodSprayFullBrute = WoundThreshold;

        // Positional hit SFX (flesh + blood) — same brute gate as spray.
        public const float ScreamMinBrute = 18f;
        public const float ScreamCooldownSeconds = 10f;

        // Organ damage mapping (zone hits → stored organ function loss).
        public const float HeadBruteToBrainDamageScale = 0.4f;
        public const float HeadBurnToBrainDamageScale = 0.25f;
        public const float ChestBruteToHeartDamageScale = 0.25f;
        public const float ChestBruteToLungDamageScale = 0.2f;
        /// <summary>A chest or groin hit off the midline: the lung on that side takes this share, the other the rest.</summary>
        public const float SameSideLungDamageScale = 1.5f;
        public const float OppositeSideLungDamageScale = 0.5f;
        /// <summary>Hits within this distance of the body's midline count as centred (no lung side).</summary>
        public const float LateralHitDeadBandMeters = 0.05f;
        public const float ChestBruteToLiverDamageScale = 0.15f;

        // Organ tick dynamics (1 Hz).
        // Mild pre-arrest hypoxia drain on brain; most brain loss is post-arrest (defib window).
        public const float CardiacArrestBrainDrainPerTick = 2.5f;
        /// <summary>Share of a hit's pain a dulled body still feels (morphine).</summary>
        public const float DulledPainShare = 0.5f;

        public const float CriticalOxyBrainDrainPerTick = 0.5f;
        public const float CriticalOxyHeartDrainPerTick = 1.5f;
        public const float CriticalBloodHeartDrainPerTick = 1f;
        public const float CriticalToxinHeartDrainPerTick = 0.5f;
        public const float OrganPerfusionBloodFloor = 0.25f;
        public const float CriticalOrganFunctionPercent = 30f;

        /// <summary>What a hurt heart, lung or liver mends a tick, in % of its function: 3 a minute (/tg/ <c>STANDARD_ORGAN_HEALING</c>).</summary>
        public const float OrganRecoveryPerTick = 0.05f;

        // Defibrillator (charge/battery deferred to Phase 7d).
        public const float DefibrillatorHeartRestorePercent = 60f;
        public const float DefibrillatorMisshockBurnDamage = 25f;

        // Field treatment (Phase 5).
        public const float BurnDressingHealAmount = 25f;

        /// <summary>Brute one brute patch takes off a zone, as much as a burn patch takes of burn (2026-12-14).</summary>
        public const float BrutePatchHealAmount = 25f;
        public const float OxygenTankOxyRelief = 0.35f;
        public const float OxygenTreatmentMoles = 5f;
        public const float CprOxyRelief = 0.25f;
        public const float CprWindupSeconds = 3f;
        public const float TransfusionBloodRestore = 0.35f;
        public const float AntitoxinReduction = 0.40f;
        public const float TreatmentBloodLowThreshold = 0.85f;
        public const float TreatmentOxyDebtThreshold = 0.05f;

        // Shock (health.md §4; tuning: Documents/plans/shock-and-downed.plan.md). Shock is 0–100+.
        public const float ShockWarningThreshold = 35f;
        public const float ShockStandThreshold = 40f;
        public const float ShockDownedThreshold = 60f;
        public const float ShockCriticalThreshold = 100f;
        public const float ShockTorsoZoneWeight = 0.35f;
        public const float ShockHeadZoneWeight = 0.5f;
        public const float ShockLimbZoneWeight = 0.15f;
        public const float ShockBurnTypeWeight = 1.3f;
        /// <summary>Share of armor-absorbed damage that still becomes shock (the blunt force of a stopped round).</summary>
        public const float ArmorShockFraction = 0.15f;
        public const float ShockSpikeBruised = 2f;
        public const float ShockSpikeWound = 5f;
        public const float ShockSpikeSevere = 8f;
        public const float ShockSpikeDisabled = 10f;
        public const float ShockSpikeSevered = 20f;
        /// <summary>Arms and legs take this share of the tier spikes, so limb shots slow rather than drop.</summary>
        public const float ShockLimbSpikeScale = 0.5f;
        /// <summary>Incoming pain becomes shock over this many seconds (1 Hz ticks) after the last hit.</summary>
        public const float ShockBuildSeconds = 3f;
        public const float ShockDecayPerSecond = 3f;
        public const float ShockFloorWound = 4f;
        public const float ShockFloorSevere = 8f;
        public const float ShockFloorDisabled = 12f;
        public const float ShockFloorSevered = 20f;
        public const float LowBloodShockScale = 60f;
        /// <summary>Stamina cap scale reached at <see cref="ShockDownedThreshold"/> (stamina.md §2).</summary>
        public const float ShockStaminaCapFloor = 0.5f;
        /// <summary>Extra spike when the head crosses into Severe (health.md §5).</summary>
        public const float ShockHeadSevereSpike = 15f;
        /// <summary>Blurred vision from a Severe / Disabled head wound (screen Concussion intensity).</summary>
        public const float HeadSevereBlur = 0.4f;
        public const float HeadDisabledBlur = 0.6f;

        // Hit reactions (combat.md §5).
        /// <summary>Damage before armor at which a hit staggers (cancels what the victim is doing) instead of only flinching.</summary>
        public const float HeavyHitStaggerDamage = 30f;
        public const float SprintTripSeconds = 2.5f;
        public const float ViewKickMinAmplitude = 0.04f;
        public const float ViewKickMaxAmplitude = 0.16f;
        public const float ViewKickSeconds = 0.25f;

        // Downed (health.md §4).
        public const float DownedCrawlSpeedMultiplier = 0.25f;
        /// <summary>One-handed weapons fired while Downed: accuracy cone × this (a very wide reticle).</summary>
        public const float DownedSpreadMultiplier = 3f;
        public const float HelpUpSeconds = 2f;
        /// <summary>World speed while standing in high shock (the slower, stumbling gait).</summary>
        public const float ShockStumbleSpeedMultiplier = 0.85f;
        /// <summary>After being helped up: slower and no sprint for this long.</summary>
        public const float UnsteadySeconds = 3f;
        public const float UnsteadySpeedMultiplier = 0.6f;

        // Limb capability multipliers.
        public const float LimbDisabledMovementMultiplier = 0.35f;
        public const float LimbSevereMovementMultiplier = 0.6f;
        public const float LimbWoundMovementMultiplier = 0.85f;
    }
}
