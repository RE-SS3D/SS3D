using System;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Grabbing;
using SS3D.Systems.Health;
using SS3D.Systems.Hunger;
using SS3D.Systems.Inventory.Restraints;
using SS3D.UI.MainHud.Components;

namespace SS3D.UI.MainHud
{
    /// <summary>
    /// The alert stack's state, for <see cref="MainHudSubSystem"/>: the body's health and atmos alert signals
    /// (<see cref="HealthAlertStackMapper"/>, <see cref="AtmosAlertStackMapper"/>) as icon severities.
    /// </summary>
    internal static class AlertStackMapping
    {
        /// <summary>
        /// Merges health + atmos alert signals and hunger into one <see cref="AlertStackState"/>.
        /// LowOxygen takes the worse of systemic oxy-debt and turf hypoxia.
        /// </summary>
        public static AlertStackState ToAlertStackState(
            HealthAlertStackMapper.HealthAlertSignals health,
            AtmosAlertStackMapper.AtmosAlertSignals atmos,
            HungerStage hunger,
            bool isFull,
            GrabStage grip = GrabStage.Drag,
            bool alight = false)
        {
            return new AlertStackState
            {
                Bleeding = ToAlertSeverity(health.Bleeding),
                Dying = ToAlertSeverity(health.Dying),
                CardiacArrest = ToAlertSeverity(health.CardiacArrest),
                LowOxygen = MaxSeverity(
                    ToAlertSeverity(health.LowOxygen),
                    ToAlertSeverity(atmos.LowOxygen)),
                Fire = ToAlertSeverity(atmos.Fire),
                Alight = alight ? AlertSeverity.Critical : AlertSeverity.None,
                Hot = ToAlertSeverity(atmos.Hot),
                Cold = ToAlertSeverity(atmos.Cold),
                LowPressure = ToAlertSeverity(atmos.LowPressure),
                HighPressure = ToAlertSeverity(atmos.HighPressure),
                SealBreach = ToAlertSeverity(atmos.SealBreach),
                Invincible = EntityInvincibility.LocalPlayerInvincible ? AlertSeverity.Warning : AlertSeverity.None,
                TankLow = ToAlertSeverity(atmos.TankLow),
                Shock = ToAlertSeverity(health.Shock),
                Held = grip == GrabStage.Hold ? AlertSeverity.Warning : AlertSeverity.None,
                Choked = grip == GrabStage.Choke ? AlertSeverity.Critical : AlertSeverity.None,
                Restrained = BodyRestraint.IsLocalPlayerCuffed ? AlertSeverity.Warning : AlertSeverity.None,
                Hunger = isFull ? AlertSeverity.Good : ToAlertSeverity(hunger),
                Radiation = BodyRadiation.LocalPlayerIrradiated ? AlertSeverity.Warning : AlertSeverity.None,
            };
        }

        /// <summary>A step for each stage (hunger.md §5).</summary>
        internal static AlertSeverity ToAlertSeverity(HungerStage stage) => stage switch
        {
            HungerStage.Slightly => AlertSeverity.Warning,
            HungerStage.Moderately => AlertSeverity.Serious,
            HungerStage.Very => AlertSeverity.Critical,
            _ => AlertSeverity.None,
        };

        private static AlertSeverity ToAlertSeverity(HealthAlertStackMapper.Severity severity) => severity switch
        {
            HealthAlertStackMapper.Severity.Warning => AlertSeverity.Warning,
            HealthAlertStackMapper.Severity.Critical => AlertSeverity.Critical,
            _ => AlertSeverity.None,
        };

        private static AlertSeverity ToAlertSeverity(AtmosAlertStackMapper.Severity severity) => severity switch
        {
            AtmosAlertStackMapper.Severity.Warning => AlertSeverity.Warning,
            AtmosAlertStackMapper.Severity.Critical => AlertSeverity.Critical,
            _ => AlertSeverity.None,
        };

        private static AlertSeverity MaxSeverity(AlertSeverity a, AlertSeverity b) =>
            (AlertSeverity)Math.Max((int)a, (int)b);
    }
}
