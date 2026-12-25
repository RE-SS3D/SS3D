using System;
using System.Collections.Generic;
using SS3D.Systems.Substances;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// How hard a body is tripping (chemistry.md §8b): a level from 0 to 1 that follows the hallucinogens in its blood, each
    /// counted against the mL of a full trip. It harms nothing. The view (<see cref="HealthScreenEffectMapper"/>) and what
    /// isn't there (<c>HallucinationSubSystem</c>) read it off <see cref="HealthSnapshot.Trip"/>. Pure.
    /// </summary>
    public static class Tripping
    {
        /// <summary>What the body alone reads as it comes on: a key in the Examine table's <c>action.</c> range.</summary>
        public const string ComesOnLine = "action.trip_felt";

        /// <summary>The body is told from here.</summary>
        public const float FeltFrom = 0.15f;

        /// <summary>Things that aren't there start here.</summary>
        public const float HallucinatesFrom = 0.25f;

        /// <summary>Seconds the level takes to close most of the gap to what the blood holds: it creeps up and lets go slowly.</summary>
        public const float FollowSeconds = 20f;

        // The snapshot goes out when it changes, and nobody sees a finer step.
        private const float SnapshotSteps = 20f;

        /// <summary>What <paramref name="blood"/>'s hallucinogens would settle the level at.</summary>
        public static float Target(IReadOnlyList<MixtureEntry> blood, ReagentRegistry registry)
        {
            float target = 0f;
            for (int i = 0; registry != null && i < blood.Count; i++)
            {
                float fullAt = registry.Get(blood[i].Reagent)?.TripMl ?? 0f;
                if (fullAt > 0f)
                {
                    target += blood[i].VolumeMl / fullAt;
                }
            }

            return Math.Min(1f, target);
        }

        public static float Step(float level, float target, float seconds) =>
            Math.Clamp(level + ((target - level) * Math.Clamp(seconds / FollowSeconds, 0f, 1f)), 0f, 1f);

        /// <summary><paramref name="snapshot"/> with how hard the body is tripping.</summary>
        public static HealthSnapshot Apply(HealthSnapshot snapshot, List<IHealthEffectModifier> modifiers)
        {
            for (int i = 0; i < modifiers.Count; i++)
            {
                snapshot.Trip = Math.Max(snapshot.Trip, (float)Math.Round(modifiers[i].Trip * SnapshotSteps) / SnapshotSteps);
            }

            return snapshot;
        }
    }
}
