using System;
using System.Collections.Generic;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// How drunk a body is and what that does (chemistry.md §8a), in /tg/'s scale and with its thresholds
    /// (<c>status_effects/debuffs/drunk.dm</c>, <c>alcohol_reagents.dm</c>): the alcohol in the blood raises one level, which
    /// always wears off. A full 250 mL glass drunk at once peaks near 16 for beer and 48 for whiskey. Pure and shared by every peer: the
    /// server keeps the level (<see cref="BodyReagents"/>) and <see cref="HealthSnapshot.Drunk"/> carries it.
    /// </summary>
    public static class Drunkenness
    {
        /// <summary>mL that count as one /tg/ unit: its 50-unit glass is our 250 mL one.</summary>
        public const float MlPerUnit = 5f;

        /// <summary>Share of an alcoholic drink in the blood the liver clears a second: /tg/'s 50 units take about 8 minutes.</summary>
        public const float AlcoholMetabolismRate = 0.005f;

        public const float FlushedFrom = 11f;
        public const float SlursFrom = 16f;
        public const float SwaysFrom = 25f;
        public const float VeryFlushedFrom = 41f;
        public const float VomitsFrom = 51f;
        public const float StumblesFrom = 61f;
        public const float BlurryFrom = 71f;
        public const float PoisonedFrom = 81f;
        public const float PassesOutAt = 91f;

        /// <summary>A passed-out body comes to below this: a minute or so later, once no more goes in.</summary>
        public const float WakesBelow = 75f;

        /// <summary>Seconds between vomits, and between stumbles, on average.</summary>
        public const float VomitEverySeconds = 67f;
        public const float StumbleEverySeconds = 20f;
        public const float StumbleSeconds = 0.8f;

        private const float GainPerSecond = 0.0025f;
        // /tg/'s water takes an eighth of a level a second off for the 0.4 units it uses up: per mL here.
        private const float SoberedPerMlWater = 0.0625f;
        private const float WearsOffShare = 0.02f;
        private const float WearsOffFlat = 0.005f;

        // /tg/'s 0.5 toxin damage a second, where 100 is critical; ours is critical at 0.75.
        private const float ToxinPerSecond = 0.00375f;

        // /tg/'s half a degree a level, on top of the gun's own.
        private const float SpreadDegreesPerLevel = 0.5f;

        // Where the drift and the sway stop growing, and the drift there.
        private const float FullSwayAt = 85f;
        private const float MaxDriftDegrees = 40f;
        private const float DriftHertz = 0.3f;

        /// <summary>The level <paramref name="seconds"/> later, with <paramref name="blood"/>'s drinks in it. Water dilutes them and sobers.</summary>
        public static float Step(float level, IReadOnlyList<MixtureEntry> blood, ReagentRegistry registry, ushort water, float seconds)
        {
            float rise = 0f;
            float alcohol = 0f;
            float diluting = 0f;
            for (int i = 0; registry != null && i < blood.Count; i++)
            {
                MixtureEntry entry = blood[i];
                if (water != ReagentRegistry.None && entry.Reagent == water)
                {
                    diluting = entry.VolumeMl;
                    level -= diluting * registry.Get(water).MetabolismRate * SoberedPerMlWater * seconds;
                }

                float strength = registry.Get(entry.Reagent)?.AlcoholStrength ?? 0f;
                if (strength > 0f)
                {
                    alcohol += entry.VolumeMl;
                    rise += Mathf.Sqrt(entry.VolumeMl / MlPerUnit) * strength;
                }
            }

            if (alcohol > 0f)
            {
                level += rise * GainPerSecond * (alcohol / (alcohol + diluting)) * seconds;
            }

            level = Mathf.Max(0f, level);
            return Mathf.Max(0f, level - (((level * WearsOffShare) + WearsOffFlat) * seconds));
        }

        /// <summary>Whether the body is out cold: from <see cref="PassesOutAt"/> until it is below <see cref="WakesBelow"/>.</summary>
        public static bool PassedOut(float level, bool wasOut) => level >= (wasOut ? WakesBelow : PassesOutAt);

        /// <summary>Toxin a second: /tg/'s, once at 81, twice at 91 and four times past 100.</summary>
        public static float ToxinRate(float level) =>
            level >= 101f ? ToxinPerSecond * 4f : level >= PassesOutAt ? ToxinPerSecond * 2f : level >= PoisonedFrom ? ToxinPerSecond : 0f;

        /// <summary>Degrees a drunk shooter's spread gains; a sober or merely tipsy one gains none.</summary>
        public static float SpreadDegrees(float level) => level >= FlushedFrom ? level * SpreadDegreesPerLevel : 0f;

        /// <summary>0–1: how far the walk and the view stray.</summary>
        public static float Sway01(float level) => Mathf.InverseLerp(SwaysFrom, FullSwayAt, level);

        /// <summary>0–1: how blurred the sight is.</summary>
        public static float Blur01(float level) => Mathf.InverseLerp(BlurryFrom, PassesOutAt, level);

        /// <summary>
        /// Degrees a drunk's path strays from where they steer at <paramref name="time"/>: a slow wander to both sides that keeps
        /// no direction for long. /tg/ turns some steps at random; on a grid that reads as a stagger, in 3D as lost input.
        /// </summary>
        public static float DriftDegrees(float level, float time)
        {
            float sway = Sway01(level);
            return sway > 0f ? sway * MaxDriftDegrees * Mathf.Clamp((Mathf.PerlinNoise(time * DriftHertz, 0.37f) * 4f) - 2f, -1f, 1f) : 0f;
        }

        /// <summary><paramref name="intent"/>, a walk's direction, turned by the drift at <paramref name="time"/>.</summary>
        public static Vector3 Stray(Vector3 intent, float level, float time) =>
            level > SwaysFrom ? Quaternion.Euler(0f, DriftDegrees(level, time), 0f) * intent : intent;

        /// <summary><paramref name="snapshot"/> with how drunk the body is, whether its pain is dulled, and out cold if it passed out.</summary>
        public static HealthSnapshot Apply(HealthSnapshot snapshot, List<IHealthEffectModifier> modifiers)
        {
            bool passedOut = false;
            for (int i = 0; i < modifiers.Count; i++)
            {
                // Whole levels: the snapshot goes out when it changes, and nothing needs finer.
                snapshot.Drunk = Math.Max(snapshot.Drunk, Mathf.Round(modifiers[i].Drunk));
                passedOut |= modifiers[i].PassedOut;
                snapshot.PainDulled |= modifiers[i].DullsPain;
            }

            if (passedOut)
            {
                snapshot.IsConscious = false;
                snapshot.CanSprint = false;
                snapshot.CanUseArms = false;
                snapshot.MovementSpeedMultiplier = 0f;
            }

            return snapshot;
        }
    }
}
