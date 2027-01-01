using SS3D.Systems.Audio;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Maps a local player's <see cref="HealthSnapshot"/> onto personal heartbeat and labored
    /// breathing cues (audio.md §4, worked example C). Deliberately diverges from
    /// <see cref="HealthScreenEffectMapper"/>'s cardiac-arrest handling: the screen vignette stays at
    /// full intensity through cardiac arrest (still dying, still worth showing), but the heartbeat
    /// sound represents an actual beating heart, so it goes silent the moment the heart stops and
    /// resumes only when a defib restarts it — "resuming on a successful defib" only makes sense if
    /// something was silenced first.
    /// Breathing is max-merged with stamina in <see cref="PersonalAudioSubSystem"/>.
    /// </summary>
    public static class HealthPersonalAudioMapper
    {
        /// <summary>Oxy debt at/above this starts labored breathing (matches soft low-O₂ alert).</summary>
        public const float BreathingOxyDebtStart = HealthConstants.LowOxygenAlertSoftStart;

        /// <summary>Oxy debt at full breathing intensity.</summary>
        public const float BreathingOxyDebtFull = HealthConstants.CriticalOxyDebt;

        /// <summary>
        /// Lung function below this starts labored breathing on its own: about one lung's worth, where self-examine says
        /// "short of breath" (health.md §7). Pressure alone floors the lungs at 75 %, so a body pulled out of a breach and then
        /// grazed in the chest used to labour until round end.
        /// </summary>
        public const float BreathingLungFunctionStart = HealthConstants.OneLungFunction;

        /// <summary>Heartbeat while pending pain will carry shock past Downed.</summary>
        public const float ShockBuildUpHeartbeat = 0.6f;

        /// <summary>Hearing muffle at full shock feel.</summary>
        public const float ShockMuffleScale = 0.8f;

        /// <summary>0 to 1: how far shock dulls the hearing of the world (<see cref="SensesView"/> applies it).</summary>
        public static float ComputeMuffle(HealthSnapshot snapshot)
        {
            if (snapshot.State == HealthState.Dead || !snapshot.IsConscious || snapshot.PainDulled)
            {
                return 0f;
            }

            return ShockSimulation.FeelIntensity(snapshot.Shock) * ShockMuffleScale;
        }

        public static float ComputeHeartbeatIntensity(HealthSnapshot snapshot)
        {
            // IsCardiacArrest is the operative flag (mirrors HealthScreenEffectMapper.ComputeDyingCritical,
            // which checks it before State) — the heart has stopped, so there's nothing to beat until a
            // defib restarts it, regardless of what State currently reads.
            if (snapshot.IsCardiacArrest)
            {
                return 0f;
            }

            // The build-up warning: pain on its way will put this body down.
            if (!snapshot.PainDulled && ShockSimulation.IsGoingDown(snapshot))
            {
                return ShockBuildUpHeartbeat;
            }

            if (snapshot.State != HealthState.Critical)
            {
                // Dead: brain function reaching zero silences it entirely.
                // Healthy: no cue outside critical/dying (audio.md §4).
                return 0f;
            }

            float brainFactor = Mathf.InverseLerp(
                100f,
                HealthConstants.ConsciousnessBrainFunctionPercent,
                snapshot.BrainFunctionPercent);
            return Mathf.Clamp01(0.4f + 0.6f * brainFactor);
        }

        /// <summary>
        /// Labored breathing from oxy debt and critical state. Vacuum / low breathability amplify
        /// via elevated oxy debt already — no separate env path required.
        /// </summary>
        public static float ComputeBreathingIntensity(HealthSnapshot snapshot)
        {
            if (snapshot.State == HealthState.Dead || !snapshot.IsConscious)
            {
                return 0f;
            }

            float fromOxy = Mathf.Clamp01(Mathf.InverseLerp(
                BreathingOxyDebtStart,
                BreathingOxyDebtFull,
                snapshot.Pools.OxyDebt));

            float fromCritical = 0f;
            if (snapshot.State == HealthState.Critical && !snapshot.IsCardiacArrest)
            {
                fromCritical = 0.55f;
            }

            // Lungs too damaged to hold a resting body steady labour (health.md §3): silent down to
            // BreathingLungFunctionStart, ramping to full at none. Lungs mend slowly, so anything milder would play for minutes on end.
            float fromLungs = Mathf.InverseLerp(BreathingLungFunctionStart, 0f, snapshot.LungFunction01);

            return Mathf.Max(fromOxy, Mathf.Max(fromCritical, fromLungs));
        }

        /// <summary>Breathing from a tank while it still gives a breath. Silences calm vacuum breathing.</summary>
        public static bool IsBreathingInternals(HealthSnapshot snapshot)
        {
            return snapshot.Environment.OnInternals
                && snapshot.Environment.TankFill > 0f
                && snapshot.IsConscious
                && snapshot.State != HealthState.Dead;
        }

        public static void Apply(HealthSnapshot snapshot, PersonalAudioSubSystem personalAudio)
        {
            if (personalAudio == null)
            {
                return;
            }

            personalAudio.SetHeartbeatIntensity(ComputeHeartbeatIntensity(snapshot), snapshot.State == HealthState.Critical);
            personalAudio.SetHealthBreathingIntensity(ComputeBreathingIntensity(snapshot));
            personalAudio.SetOnInternals(IsBreathingInternals(snapshot));
        }

        public static void Clear(PersonalAudioSubSystem personalAudio)
        {
            if (personalAudio == null)
            {
                return;
            }

            personalAudio.SetHeartbeatIntensity(0f);
            personalAudio.ClearHealthBreathing();
            personalAudio.SetOnInternals(false);
        }
    }
}
