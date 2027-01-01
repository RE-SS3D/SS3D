using System.Collections.Generic;

namespace SS3D.Systems.Botany
{
    /// <summary>What the trait genes have in common: their names, which can be cut out, and which can't share a plant.</summary>
    public static class PlantTraits
    {
        /// <summary>The kinds of light; a plant gives off one.</summary>
        public const PlantTrait Glows =
            PlantTrait.Bioluminescence | PlantTrait.YellowGlow | PlantTrait.GreenGlow | PlantTrait.ShadowGlow;

        /// <summary>What a plant is; it is one of these at most.</summary>
        public const PlantTrait PlantTypes = PlantTrait.WeedAdaptation | PlantTrait.FungalVitality;

        /// <summary>Genes the shears can't cut.</summary>
        public const PlantTrait Fixed = PlantTypes | PlantTrait.Carnivory | PlantTrait.SoilLover;

        /// <summary>Genes a very unstable plant can gain by itself (/tg/'s <c>PLANT_GENE_MUTATABLE</c>).</summary>
        private static readonly PlantTrait[] Random =
        {
            PlantTrait.PerennialGrowth, PlantTrait.SlipperySkin, PlantTrait.Bioluminescence, PlantTrait.YellowGlow,
            PlantTrait.GreenGlow, PlantTrait.ShadowGlow, PlantTrait.DensifiedChemicals, PlantTrait.LiquidContents,
            PlantTrait.HypodermicPrickles, PlantTrait.ConservedGenetics, PlantTrait.ToxinResistance,
            PlantTrait.InvasiveSpreading,
        };

        private static readonly (PlantTrait Trait, string Name)[] Named =
        {
            (PlantTrait.PerennialGrowth, "Perennial growth"),
            (PlantTrait.SlipperySkin, "Slippery skin"),
            (PlantTrait.Bioluminescence, "Bioluminescence"),
            (PlantTrait.YellowGlow, "Yellow bioluminescence"),
            (PlantTrait.GreenGlow, "Green bioluminescence"),
            (PlantTrait.ShadowGlow, "Shadow emission"),
            (PlantTrait.DensifiedChemicals, "Densified chemicals"),
            (PlantTrait.LiquidContents, "Liquid contents"),
            (PlantTrait.HypodermicPrickles, "Hypodermic prickles"),
            (PlantTrait.ProsophobicInclination, "Prosophobic inclination"),
            (PlantTrait.SymbioticResilience, "Symbiotic resilience"),
            (PlantTrait.ConservedGenetics, "Conserved genetics"),
            (PlantTrait.ToxinResistance, "Toxin resistance"),
            (PlantTrait.Carnivory, "Obligate carnivory"),
            (PlantTrait.WeedAdaptation, "Weed adaptation"),
            (PlantTrait.FungalVitality, "Fungal vitality"),
            (PlantTrait.InvasiveSpreading, "Invasive spreading"),
            (PlantTrait.SoilLover, "Soil lover"),
        };

        public static IReadOnlyList<PlantTrait> RandomGenes => Random;

        public static string NameOf(PlantTrait trait)
        {
            foreach ((PlantTrait known, string name) in Named)
            {
                if (known == trait)
                {
                    return name;
                }
            }

            return trait.ToString();
        }

        /// <summary>Each gene in <paramref name="traits"/>, in the enum's order.</summary>
        public static List<PlantTrait> Split(PlantTrait traits)
        {
            var split = new List<PlantTrait>();
            foreach ((PlantTrait known, string _) in Named)
            {
                if ((traits & known) != 0)
                {
                    split.Add(known);
                }
            }

            return split;
        }

        /// <summary>Whether <paramref name="gene"/> can join a plant that has <paramref name="traits"/>.</summary>
        public static bool CanAdd(PlantTrait traits, PlantTrait gene)
        {
            if (gene == PlantTrait.None || (traits & gene) != 0)
            {
                return false;
            }

            return !((gene & Glows) != 0 && (traits & Glows) != 0) && !((gene & PlantTypes) != 0 && (traits & PlantTypes) != 0);
        }
    }
}
