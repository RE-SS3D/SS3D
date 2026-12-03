using System;

namespace SS3D.Systems.Health
{
    [Serializable]
    public struct ZoneDamageState
    {
        public float Brute;
        public float Burn;
        public WoundSeverity Severity;
        public float BleedingRate;
        public bool IsDisabled;
        public bool IsSplinted;
        public bool IsSevered;

        /// <summary>
        /// Share of <see cref="Brute"/> dealt by slashing hits, 0–1, weighted by brute; zeroed when Brute reaches 0.
        /// </summary>
        public float SlashShare;

        /// <summary>
        /// Share of <see cref="Brute"/> dealt by blunt hits, 0–1, weighted by brute; zeroed when Brute reaches 0.
        /// What's left over is piercing, so a zero-initialised zone reads as piercing.
        /// </summary>
        public float BluntShare;

        /// <summary>
        /// Bleeding multiplier from the brute mix: slash 1.5, piercing 1.0, blunt 0.5, blended by share.
        /// </summary>
        public float BleedBias => 1f + (HealthConstants.SlashBleedMultiplier - 1f) * SlashShare
            + (HealthConstants.BluntBleedMultiplier - 1f) * BluntShare;

        public static ZoneDamageState Default => new()
        {
            Brute = 0f,
            Burn = 0f,
            Severity = WoundSeverity.None,
            BleedingRate = 0f,
            IsDisabled = false,
            IsSplinted = false,
            IsSevered = false,
            SlashShare = 0f,
            BluntShare = 0f,
        };
    }
}
