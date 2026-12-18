using System;

namespace SS3D.Systems.Health
{
    /// <summary>A body's radiation: how much it carries and when its next blister bursts.</summary>
    [Serializable]
    public struct RadiationState
    {
        /// <summary>0 is clean; 1 is a full dose, such as standing near a delamination.</summary>
        public float Load;

        /// <summary>Seconds until the next burn blister.</summary>
        public float BlisterIn;

        public bool IsIrradiated => Load > 0f;
    }

    /// <summary>
    /// Being irradiated (health.md §2, /tg/ <c>status_effects/debuffs/radiation.dm</c>). /tg/'s status is on or off and
    /// lives on toxin damage; SS3D gives it its own load (plan decision 48) because the liver clears ordinary toxin
    /// in seconds. While irradiated, toxin builds faster than the liver clears it (~0.4 over five untreated minutes from
    /// a full dose), and every 30–60 s a random body part blisters for 12 burn as on /tg/. The load wears off over
    /// ten minutes; antitoxin takes half a dose off. No mutations, hair loss or vomiting (health.md §9).
    /// </summary>
    public static class RadiationSimulation
    {
        /// <summary>A whole dose: a delamination nearby (/tg/ <c>SSradiation.irradiate</c>).</summary>
        public const float FullDose = 1f;

        /// <summary>One pulse that got through (/tg/ <c>radiation_pulse</c> irradiating a body).</summary>
        public const float PulseDose = 0.25f;

        /// <summary>A full dose is gone after this long untreated (s).</summary>
        public const float WearOffSeconds = 600f;

        /// <summary>Toxin added beyond what the liver clears, per second at a full load.</summary>
        public const float NetToxinPerSecondAtFullLoad = 0.0018f;

        /// <summary>/tg/ <c>burn_effects</c>: 12 burn on a random body part.</summary>
        public const float BlisterBurn = 12f;

        public const float BlisterMinSeconds = 30f;
        public const float BlisterMaxSeconds = 60f;

        /// <summary>Load one antitoxin dose takes off.</summary>
        public const float AntitoxinLoadReduction = 0.5f;

        public static void Irradiate(ref RadiationState state, float dose, Random random)
        {
            if (dose <= 0f)
                return;

            if (!state.IsIrradiated)
                state.BlisterIn = NextBlister(random);

            state.Load = Math.Min(FullDose, state.Load + dose);
        }

        /// <summary>
        /// Toxin the body takes in this second: all the liver can clear plus the radiation's own share, so the pool rises
        /// whatever the liver's health.
        /// </summary>
        public static float ToxinIntake(RadiationState state, float liverClearance) =>
            state.IsIrradiated ? Math.Max(0f, liverClearance) + NetToxinPerSecondAtFullLoad * state.Load : 0f;

        /// <summary>Wears the load down; returns true when a blister bursts this tick.</summary>
        public static bool Tick(ref RadiationState state, float deltaSeconds, Random random)
        {
            if (!state.IsIrradiated)
                return false;

            state.Load = Math.Max(0f, state.Load - deltaSeconds / WearOffSeconds);
            if (!state.IsIrradiated)
            {
                state.BlisterIn = 0f;
                return false;
            }

            state.BlisterIn -= deltaSeconds;
            if (state.BlisterIn > 0f)
                return false;

            state.BlisterIn = NextBlister(random);
            return true;
        }

        public static void ApplyAntitoxin(ref RadiationState state, float reduction = AntitoxinLoadReduction)
        {
            state.Load = Math.Max(0f, state.Load - reduction);
            if (!state.IsIrradiated)
                state.BlisterIn = 0f;
        }

        /// <summary>/tg/ <c>wearing_rad_protected_clothing</c>: protected only when every body part is covered.</summary>
        public static bool IsFullyProtected(BodyZoneMask covered)
        {
            for (int i = 0; i < HealthConstants.ZoneCount; i++)
            {
                if (!covered.Contains((BodyZone)i))
                    return false;
            }

            return true;
        }

        private static float NextBlister(Random random) =>
            BlisterMinSeconds + (float)(random?.NextDouble() ?? 0.5) * (BlisterMaxSeconds - BlisterMinSeconds);
    }
}
