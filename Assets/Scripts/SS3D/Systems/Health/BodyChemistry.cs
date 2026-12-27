using System;
using System.Collections.Generic;
using SS3D.Systems.Substances;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// A body's reagents (chemistry.md §8–§9, 2026-12_matter-model.md phase 3), as pure steps over its two mixes. The
    /// stomach passes a share of each reagent to the blood every second. In the blood each reagent moves the systemic pools
    /// by its <see cref="ReagentDefinition.BodyEffects"/> for every mL there, poisons past its overdose threshold, and is
    /// cleared at its <see cref="ReagentDefinition.MetabolismRate"/> share a second times the liver's function, but for a medicine. Clearing a
    /// share, not a fixed amount, makes a dose's whole effect grow with the dose, not its square. Nothing here allocates.
    /// </summary>
    public static class BodyChemistry
    {
        /// <summary>Share of each reagent in the stomach that reaches the blood a second.</summary>
        public const float StomachAbsorbedPerSecond = 0.1f;

        /// <summary>The least the stomach passes of a reagent a second, so a last few mL don't linger for minutes.</summary>
        public const float StomachAbsorbedMinMlPerSecond = 0.5f;

        /// <summary>The least a healthy liver clears of a reagent a second, so a dose ends instead of tailing off.</summary>
        public const float MetabolisedMinMlPerSecond = 0.05f;

        /// <summary>Toxin a second for each mL of a reagent past its overdose threshold: a little over sickens, far over kills.</summary>
        public const float OverdoseToxinPerMlSecond = 0.0026f;

        /// <summary>The most the stomach holds, in mL; more is refused.</summary>
        public const float StomachCapacityMl = 1000f;

        /// <summary>The most reagent, all kinds together, the blood carries besides blood itself, in mL; more is refused.</summary>
        public const float BloodReagentCapacityMl = 1000f;

        /// <summary>
        /// What the stomach leaves free of that, in mL: drink stays in the blood for minutes, and a drunk must still be able to
        /// take an injection.
        /// </summary>
        public const float BloodKeptForInjectionsMl = 100f;

        /// <summary>
        /// Moves <paramref name="seconds"/> of absorption from <paramref name="stomach"/> to <paramref name="blood"/>: a
        /// <see cref="StomachAbsorbedPerSecond"/> share of each reagent, at least <see cref="StomachAbsorbedMinMlPerSecond"/>.
        /// What the blood has no room for stays in the stomach. Returns the mL moved.
        /// </summary>
        public static float Absorb(List<MixtureEntry> stomach, List<MixtureEntry> blood, float seconds)
        {
            float moved = 0f;
            for (int i = stomach.Count - 1; i >= 0; i--)
            {
                MixtureEntry entry = stomach[i];
                float want = Math.Min(entry.VolumeMl,
                    Math.Max(entry.VolumeMl * StomachAbsorbedPerSecond, StomachAbsorbedMinMlPerSecond) * seconds);
                float room = Math.Max(0f, BloodReagentCapacityMl - BloodKeptForInjectionsMl - MixtureOperations.TotalVolumeMl(blood));
                float taken = MixtureOperations.Add(blood, entry.Reagent, want, room);
                MixtureOperations.Remove(stomach, entry.Reagent, taken);
                moved += taken;
            }

            return moved;
        }

        /// <summary>Whether <paramref name="blood"/> holds a critical body, whether it holds enough of a painkiller to dull pain, and whether it holds a stimulant.</summary>
        public static (bool Critical, bool Pain, bool Stimulant) Holds(List<MixtureEntry> blood, ReagentRegistry registry)
        {
            bool critical = false;
            bool pain = false;
            bool stimulant = false;
            for (int i = 0; registry != null && i < blood.Count; i++)
            {
                ReagentDefinition reagent = registry.Get(blood[i].Reagent);
                critical |= reagent != null && reagent.HoldsCritical;
                pain |= reagent != null && reagent.PainkillerFromMl > 0f && blood[i].VolumeMl >= reagent.PainkillerFromMl;
                stimulant |= reagent != null && reagent.IsStimulant;
            }

            return (critical, pain, stimulant);
        }

        /// <summary>Whether <paramref name="blood"/> holds anything that stops toxin recovery (<see cref="ReagentBodyEffect.StopsToxinRecovery"/>).</summary>
        public static bool StopsToxinRecovery(List<MixtureEntry> blood, ReagentRegistry registry)
        {
            for (int i = 0; registry != null && i < blood.Count; i++)
            {
                IReadOnlyList<ReagentBodyEffect> effects = registry.Get(blood[i].Reagent)?.BodyEffects;
                for (int e = 0; effects != null && e < effects.Count; e++)
                {
                    if (effects[e].StopsToxinRecovery)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// <paramref name="seconds"/> of metabolism: each reagent in <paramref name="blood"/> applies its effects and
        /// overdose for what is there now, then the liver clears its share, scaled by <paramref name="liverFunction01"/>.
        /// A failed liver clears nothing, so what it should have cleared keeps working (/tg/'s liverless metabolism).
        /// Returns <paramref name="pools"/> moved, toxin and oxygen debt kept at 0 and up, blood within 0–1.
        /// </summary>
        public static SystemicPools Metabolise(
            List<MixtureEntry> blood,
            ReagentRegistry registry,
            float liverFunction01,
            float seconds,
            SystemicPools pools) => Metabolise(blood, registry, liverFunction01, seconds, pools, out _);

        /// <inheritdoc cref="Metabolise(List{MixtureEntry}, ReagentRegistry, float, float, SystemicPools)"/>
        /// <param name="change">What it did to the zones, the brain and the radiation load.</param>
        public static SystemicPools Metabolise(
            List<MixtureEntry> blood,
            ReagentRegistry registry,
            float liverFunction01,
            float seconds,
            SystemicPools pools,
            out BodyChange change)
        {
            change = default;
            if (registry == null)
            {
                return pools;
            }

            float liver = Math.Clamp(liverFunction01, 0f, 1f);
            float overdoseMl = 0f;
            for (int i = blood.Count - 1; i >= 0; i--)
            {
                MixtureEntry entry = blood[i];
                ReagentDefinition reagent = registry.Get(entry.Reagent);
                if (reagent == null)
                {
                    blood.RemoveAt(i);
                    continue;
                }

                IReadOnlyList<ReagentBodyEffect> effects = reagent.BodyEffects;
                for (int e = 0; e < effects.Count; e++)
                {
                    // Past its line a medicine clears no more toxin, or an antitoxin overdose would cure itself.
                    bool clearsToxin = effects[e].Pool == BodyPool.Toxin && effects[e].PerMlSecond < 0f;
                    float working = clearsToxin ? Math.Min(entry.VolumeMl, reagent.OverdoseThresholdMl) : entry.VolumeMl;
                    pools = Act(pools, effects[e], working * seconds, ref change);
                }

                overdoseMl += Math.Max(0f, entry.VolumeMl - reagent.OverdoseThresholdMl);
                MixtureOperations.Remove(blood, entry.Reagent, Cleared(entry.VolumeMl, reagent, liver, seconds));
            }

            pools = Move(pools, BodyPool.Toxin, OverdoseToxinPerMlSecond * overdoseMl * seconds);
            return pools;
        }

        /// <summary>mL the liver clears of <paramref name="volumeMl"/> of a reagent in the blood: its share, or the least there is, and no more than there is.</summary>
        public static float Cleared(float volumeMl, ReagentDefinition reagent, float liverFunction01, float seconds)
        {
            float clearing = reagent.ClearsWithoutLiver ? 1f : Math.Clamp(liverFunction01, 0f, 1f);
            return Math.Min(volumeMl, Math.Max(volumeMl * reagent.MetabolismRate, MetabolisedMinMlPerSecond) * clearing * seconds);
        }

        /// <summary>
        /// Takes a <paramref name="share"/> (0–1) of every reagent in <paramref name="blood"/> and adds it to
        /// <paramref name="into"/>: what lost blood carries out of the body.
        /// </summary>
        public static void TakeShare(List<MixtureEntry> blood, float share, List<MixtureEntry> into)
        {
            share = Math.Clamp(share, 0f, 1f);
            if (share <= 0f)
            {
                return;
            }

            for (int i = blood.Count - 1; i >= 0; i--)
            {
                MixtureEntry entry = blood[i];
                float taken = MixtureOperations.Remove(blood, entry.Reagent, entry.VolumeMl * share);
                MixtureOperations.Add(into, entry.Reagent, taken, float.PositiveInfinity);
            }
        }

        // One effect of a reagent for mL-seconds of it: a pool moves here, the rest is the controller's to apply.
        private static SystemicPools Act(SystemicPools pools, ReagentBodyEffect effect, float mlSeconds, ref BodyChange change)
        {
            float amount = effect.PerMlSecond * mlSeconds;
            switch (effect.Pool)
            {
                case BodyPool.Brute:
                    change.Brute += amount;
                    return pools;
                case BodyPool.Burn:
                    change.Burn += amount;
                    return pools;
                case BodyPool.Brain:
                    change.Brain += amount;
                    return pools;
                case BodyPool.Irradiation:
                    change.Irradiation += amount;
                    return pools;
            }

            float before = effect.Pool == BodyPool.OxyDebt ? pools.OxyDebt : 0f;
            pools = Move(pools, effect.Pool, amount);
            if (effect.ToxinPerRemoved > 0f && effect.Pool == BodyPool.OxyDebt)
            {
                pools = Move(pools, BodyPool.Toxin, Math.Max(0f, before - pools.OxyDebt) * effect.ToxinPerRemoved);
            }

            return pools;
        }

        /// <summary><paramref name="pools"/> with one pool moved by <paramref name="amount"/>.</summary>
        public static SystemicPools Move(SystemicPools pools, BodyPool pool, float amount)
        {
            switch (pool)
            {
                case BodyPool.Toxin:
                    pools.ToxinConcentration = Math.Max(0f, pools.ToxinConcentration + amount);
                    break;
                case BodyPool.OxyDebt:
                    pools.OxyDebt = Math.Max(0f, pools.OxyDebt + amount);
                    break;
                case BodyPool.Blood:
                    pools.BloodVolumeRatio = Math.Clamp(pools.BloodVolumeRatio + amount, 0f, 1f);
                    break;
            }

            return pools;
        }
    }
}
