using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace SS3D.Systems.Botany
{
    /// <summary>
    /// How seeds change (botany.md §5–§6): drift, mutation, cross-pollination, shears and grafts, with /tg/'s numbers
    /// (<c>seeds.dm</c>, <c>plant_genes.dm</c>). Plain rules on <see cref="SeedGenome"/>s; the server calls them.
    /// </summary>
    public static class GenomeRules
    {
        public const int MaxYield = 10;

        /// <summary>Instability at which numbers drift, at which they drift twice as far, and so on (botany.md §5).</summary>
        public const float DriftsFrom = 20f;
        public const float DriftsFarFrom = 40f;
        public const float SpeciesMutatesFrom = 60f;
        public const float GainsGenesFrom = 80f;
        public const float ProduceMutatesFrom = 30f;

        /// <summary>Health a plant must have more of to survive the shears, and what they cost it.</summary>
        public const float ShearHealth = 15f;

        /// <summary>Health a graft costs the plant it is cut from.</summary>
        public const float GraftHealth = 5f;

        /// <summary>mL of reagents produce holds at potency 100.</summary>
        public const float ProduceVolumeMl = 100f;

        private const int MostReagentGenes = 8;

        public static bool Chance(Random random, float percent) => random.NextDouble() * 100d < percent;

        /// <summary>A whole number from <paramref name="low"/> to <paramref name="high"/>, both included.</summary>
        public static int Roll(Random random, int low, int high) => random.Next(low, high + 1);

        /// <summary>Its numbers drift: a little, or <paramref name="far"/> with an unstable plant.</summary>
        public static void Drift(ref SeedGenome genome, Random random, bool far)
        {
            if (genome.Has(PlantTrait.SymbioticResilience))
            {
                return;
            }

            int twice = far ? 2 : 1;
            genome.Lifespan += Either(random, 2 * twice);
            genome.Endurance += Either(random, 5 * twice);
            genome.Production += Either(random, twice);
            genome.Yield += Either(random, 2 * twice);
            genome.Potency += Either(random, 25 * twice);
            genome.WeedRate += Either(random, 2 * twice);
            genome.WeedChance += Either(random, 5 * twice);
            genome.Instability += Either(random, 3);
            genome.Clamp();
        }

        /// <summary>
        /// Turns it into one of its crop's mutations: the new crop's own numbers, drifted far, with the genes it can carry over
        /// and half its instability. False when it can't.
        /// </summary>
        public static bool TryMutateSpecies(ref SeedGenome genome, IPlantSpecies species, Random random)
        {
            IReadOnlyList<ushort> into = species.MutationsOf(genome.Species);
            if (genome.Has(PlantTrait.ProsophobicInclination) || into == null || into.Count == 0)
            {
                return false;
            }

            SeedGenome mutated = species.NewSeed(into[random.Next(into.Count)]);
            if (mutated.IsNone)
            {
                return false;
            }

            foreach (PlantTrait gene in PlantTraits.Split(genome.Traits & ~PlantTraits.Fixed))
            {
                if (PlantTraits.CanAdd(mutated.Traits, gene))
                {
                    mutated.Traits |= gene;
                }
            }

            Drift(ref mutated, random, true);
            mutated.Instability = genome.Instability * 0.5f;
            mutated.Clamp();
            genome = mutated;
            return true;
        }

        /// <summary>It gains a trait gene it can carry. False when the one it drew doesn't fit.</summary>
        public static bool TryGainGene(ref SeedGenome genome, Random random)
        {
            PlantTrait gene = PlantTraits.RandomGenes[random.Next(PlantTraits.RandomGenes.Count)];
            return TryAddGene(ref genome, gene);
        }

        public static bool TryAddGene(ref SeedGenome genome, PlantTrait gene)
        {
            if (!PlantTraits.CanAdd(genome.Traits, gene))
            {
                return false;
            }

            genome.Traits |= gene;
            genome.Clamp();
            return true;
        }

        /// <summary>
        /// A step beside a living <paramref name="neighbour"/>: its numbers move toward the neighbour's, and an unstable plant may
        /// take up one of its reagents, or more of one both have.
        /// </summary>
        public static void Pollinate(ref SeedGenome genome, in SeedGenome neighbour, Random random)
        {
            float before = genome.Instability;
            genome.Potency += Mathf.RoundToInt((neighbour.Potency - genome.Potency) * 0.1f);
            genome.Yield += Mathf.RoundToInt((neighbour.Yield - genome.Yield) * 0.5f);
            if (!genome.Has(PlantTrait.ConservedGenetics))
            {
                genome.Instability += (neighbour.Instability - genome.Instability) * 0.1f;
            }

            if (before >= DriftsFrom && neighbour.Reagents is { Length: > 0 } && Chance(random, ReagentCrossPercent))
            {
                TakeUp(ref genome, neighbour.Reagents[random.Next(neighbour.Reagents.Length)]);
            }

            genome.Clamp();
        }

        /// <summary>Cuts <paramref name="gene"/> out. False when it isn't there or can't be cut.</summary>
        public static bool TryShear(ref SeedGenome genome, PlantTrait gene)
        {
            if (!genome.Has(gene) || (gene & PlantTraits.Fixed) != 0)
            {
                return false;
            }

            genome.Traits &= ~gene;
            return true;
        }

        /// <summary>
        /// Joins a graft of <paramref name="donor"/>: its crop's graft gene, and two thirds of the way to each of its numbers
        /// that is better.
        /// </summary>
        public static void ApplyGraft(ref SeedGenome genome, in SeedGenome donor, PlantTrait gene)
        {
            TryAddGene(ref genome, gene);
            genome.Lifespan = Better(genome.Lifespan, donor.Lifespan, 1);
            genome.Endurance = Better(genome.Endurance, donor.Endurance, 1);
            genome.Yield = Better(genome.Yield, donor.Yield, 1);
            genome.Production = Better(genome.Production, donor.Production, -1);
            genome.WeedRate = Better(genome.WeedRate, donor.WeedRate, -1);
            genome.WeedChance = Better(genome.WeedChance, donor.WeedChance, -1);
            genome.Clamp();
        }

        /// <summary>
        /// The seeds of one harvest, one for each piece of produce; none when it yields nothing. In a tray of water a soil lover
        /// gives less, and an unstable plant's produce may be a mutation.
        /// </summary>
        public static List<SeedGenome> Harvest(in SeedGenome genome, bool inSoil, IPlantSpecies species, Random random)
        {
            bool uprooted = genome.Has(PlantTrait.SoilLover) && !inSoil;
            int count = uprooted ? Mathf.FloorToInt(genome.Yield * 0.7f) : genome.Yield;
            var produce = new List<SeedGenome>(count);
            for (int i = 0; i < count; i++)
            {
                SeedGenome each = genome;
                if (uprooted)
                {
                    each.Potency = Mathf.RoundToInt(each.Potency * (0.5f + 0.3f * (float)random.NextDouble()));
                }

                if (each.Instability >= ProduceMutatesFrom && Chance(random, each.Instability / 3f))
                {
                    TryMutateSpecies(ref each, species, random);
                }

                produce.Add(each);
            }

            return produce;
        }

        /// <summary>mL of <paramref name="gene"/>'s reagent in a piece of produce of <paramref name="genome"/>; at least one.</summary>
        public static float ReagentMl(in SeedGenome genome, ReagentGene gene)
        {
            float total = 0f;
            foreach (ReagentGene each in genome.Reagents)
            {
                total += each.Rate;
            }

            float share = total > 1f ? gene.Rate / total : gene.Rate;
            return Mathf.Max(1f, Mathf.Round(CapacityMl(genome) * genome.Potency / 100f * share));
        }

        /// <summary>mL a piece of its produce can hold.</summary>
        public static float CapacityMl(in SeedGenome genome) =>
            genome.Has(PlantTrait.DensifiedChemicals) ? ProduceVolumeMl * 2f : ProduceVolumeMl;

        /// <summary>How big its produce is next to the model.</summary>
        public static float ProduceScale(int potency) => Mathf.Lerp(0.75f, 1.25f, potency / 100f);

        private const float ReagentCrossPercent = 70f;

        private static void TakeUp(ref SeedGenome genome, ReagentGene taken)
        {
            ReagentGene[] own = genome.Reagents ?? Array.Empty<ReagentGene>();
            int at = Array.FindIndex(own, gene => gene.Reagent == taken.Reagent);
            if (at < 0 && own.Length >= MostReagentGenes || at >= 0 && own[at].Rate >= taken.Rate)
            {
                return;
            }

            var changed = new ReagentGene[at < 0 ? own.Length + 1 : own.Length];
            own.CopyTo(changed, 0);
            changed[at < 0 ? own.Length : at] = taken;
            genome.Reagents = changed;
        }

        private static int Better(int own, int donor, int sign) =>
            (donor - own) * sign > 0 ? own + Mathf.RoundToInt((donor - own) * 2f / 3f) : own;

        private static int Either(Random random, int most) => Roll(random, -most, most);
    }
}
