using System.Collections.Generic;

namespace SS3D.Systems.Botany
{
    /// <summary>The crops the genetics need to know of; <see cref="PlantCatalog"/> in the game.</summary>
    public interface IPlantSpecies
    {
        /// <summary>A fresh seed of <paramref name="species"/>, with the crop's own numbers.</summary>
        SeedGenome NewSeed(ushort species);

        /// <summary>The crops <paramref name="species"/> can turn into.</summary>
        IReadOnlyList<ushort> MutationsOf(ushort species);

        /// <summary>The gene a graft of <paramref name="species"/> passes on.</summary>
        PlantTrait GraftGeneOf(ushort species);

        /// <summary>What a tray full of weeds can grow.</summary>
        IReadOnlyList<ushort> WildSpecies { get; }
    }
}
