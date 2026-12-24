using System;
using System.Collections.Generic;
using SS3D.Systems.Substances;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// How sedated a body is (chemistry.md §8): a level that follows the sedatives in its blood, each counted against the mL
    /// that puts a body to sleep. Separate from drink and from harm to the brain: it always wears off. Pure.
    /// </summary>
    public static class Sedation
    {
        /// <summary>What the patient alone reads as it sets in: a key in the Examine table's <c>action.</c> range.</summary>
        public const string DrowsyLine = "action.drowsy_felt";

        /// <summary><c>ActionVisibility.TargetOnly</c>, which this folder can't see.</summary>
        public const byte OnlyThePatient = 2;

        /// <summary>The patient is told they feel drowsy from here, and one asleep wakes below it.</summary>
        public const float DrowsyFrom = 0.5f;

        public const float AsleepFrom = 1f;

        /// <summary>Seconds the level takes to close most of the gap to what the blood holds.</summary>
        public const float FollowSeconds = 10f;

        /// <summary>What <paramref name="blood"/>'s sedatives would settle the level at.</summary>
        public static float Target(IReadOnlyList<MixtureEntry> blood, ReagentRegistry registry)
        {
            float target = 0f;
            for (int i = 0; registry != null && i < blood.Count; i++)
            {
                float sleepsAt = registry.Get(blood[i].Reagent)?.SedationMl ?? 0f;
                if (sleepsAt > 0f)
                {
                    target += blood[i].VolumeMl / sleepsAt;
                }
            }

            return target;
        }

        public static float Step(float level, float target, float seconds) =>
            Math.Max(0f, level + ((target - level) * Math.Clamp(seconds / FollowSeconds, 0f, 1f)));

        public static bool IsAsleep(float level, bool wasAsleep) => level >= (wasAsleep ? DrowsyFrom : AsleepFrom);
    }
}
