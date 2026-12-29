using System;
using UnityEngine;

namespace SS3D.Systems.Botany
{
    /// <summary>One reagent a plant puts in its produce, and the share of the produce's volume it fills at potency 100.</summary>
    [Serializable]
    public struct ReagentGene
    {
        /// <summary>The reagent's registry index.</summary>
        public ushort Reagent;

        public float Rate;

        public ReagentGene(ushort reagent, float rate)
        {
            Reagent = reagent;
            Rate = rate;
        }
    }

    /// <summary>
    /// Everything a seed passes on (botany.md §5; /tg/'s <c>/obj/item/seeds</c>): its crop, its numbers, its trait genes and
    /// its reagents. A value: copying it copies the seed. <see cref="Reagents"/> is shared between copies, so replace it, never
    /// write into it.
    /// </summary>
    public struct SeedGenome
    {
        /// <summary>The crop's id in <see cref="PlantCatalog"/>; 0 is no seed.</summary>
        public ushort Species;

        public int Potency;
        public int Yield;
        public int Maturation;
        public int Production;
        public int Lifespan;
        public int Endurance;
        public float Instability;
        public int WeedRate;
        public int WeedChance;
        public PlantTrait Traits;
        public ReagentGene[] Reagents;

        public readonly bool IsNone => Species == 0;

        public readonly bool Has(PlantTrait trait) => (Traits & trait) != 0;

        /// <summary>Whether a seed with <paramref name="other"/> is the same seed, down to each number and gene.</summary>
        public readonly bool SameAs(in SeedGenome other)
        {
            if (Species != other.Species || Potency != other.Potency || Yield != other.Yield || Maturation != other.Maturation
                || Production != other.Production || Lifespan != other.Lifespan || Endurance != other.Endurance
                || !Mathf.Approximately(Instability, other.Instability) || WeedRate != other.WeedRate
                || WeedChance != other.WeedChance || Traits != other.Traits)
            {
                return false;
            }

            int count = Reagents?.Length ?? 0;
            if (count != (other.Reagents?.Length ?? 0))
            {
                return false;
            }

            for (int i = 0; i < count; i++)
            {
                if (Reagents[i].Reagent != other.Reagents[i].Reagent || !Mathf.Approximately(Reagents[i].Rate, other.Reagents[i].Rate))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>The steps before it first bears: it matures, then takes a production time.</summary>
        public readonly int FirstHarvestAge => Maturation + Production;

        /// <summary>Keeps every number within /tg/'s limits (<c>seeds.dm</c>'s <c>adjust_*</c>).</summary>
        public void Clamp()
        {
            int leastYield = Has(PlantTrait.FungalVitality) ? 1 : 0;
            int mostYield = Has(PlantTrait.DensifiedChemicals) ? GenomeRules.MaxYield / 2 : GenomeRules.MaxYield;
            Yield = Mathf.Clamp(Yield, leastYield, mostYield);
            Potency = Mathf.Clamp(Potency, 0, 100);
            Lifespan = Mathf.Clamp(Lifespan, 10, 100);
            Endurance = Mathf.Clamp(Endurance, 10, 100);
            Production = Mathf.Clamp(Production, 1, 10);
            Maturation = Mathf.Max(1, Maturation);
            Instability = Mathf.Clamp(Instability, 0f, 100f);
            WeedRate = Mathf.Clamp(WeedRate, 0, 10);
            WeedChance = Mathf.Clamp(WeedChance, 0, 67);
        }
    }
}
