using System;

namespace SS3D.Systems.Botany
{
    /// <summary>The trait genes a seed can carry (botany.md §6). Saved nowhere and synced as a mask, so append only.</summary>
    [Flags]
    public enum PlantTrait
    {
        None = 0,
        PerennialGrowth = 1 << 0,
        SlipperySkin = 1 << 1,
        Bioluminescence = 1 << 2,
        YellowGlow = 1 << 3,
        GreenGlow = 1 << 4,
        ShadowGlow = 1 << 5,
        DensifiedChemicals = 1 << 6,
        LiquidContents = 1 << 7,
        HypodermicPrickles = 1 << 8,
        ProsophobicInclination = 1 << 9,
        SymbioticResilience = 1 << 10,
        ConservedGenetics = 1 << 11,
        ToxinResistance = 1 << 12,
        Carnivory = 1 << 13,
        WeedAdaptation = 1 << 14,
        FungalVitality = 1 << 15,
        InvasiveSpreading = 1 << 16,
        SoilLover = 1 << 17,
    }
}
