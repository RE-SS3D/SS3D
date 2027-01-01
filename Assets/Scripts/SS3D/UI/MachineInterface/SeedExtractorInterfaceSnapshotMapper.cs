using System;
using System.Globalization;
using System.Linq;
using SS3D.Systems.Botany;

namespace SS3D.UI.MachineInterface
{
    /// <summary>The seed extractor panel's words: its piles by crop, the most potent first.</summary>
    public static class SeedExtractorInterfaceSnapshotMapper
    {
        public static SeedExtractorInterfaceViewModel ToViewModel(SeedExtractorInterfaceSnapshot snapshot)
        {
            var model = new SeedExtractorInterfaceViewModel { Subtitle = snapshot.Subtitle };
            foreach (SeedPile pile in (snapshot.Piles ?? Array.Empty<SeedPile>())
                         .OrderBy(pile => PlantTray.NameOf(pile.Genome.Species), StringComparer.Ordinal)
                         .ThenByDescending(pile => pile.Genome.Potency).ThenBy(pile => pile.Id))
            {
                model.Rows.Add(new SeedPileRow(pile.Id, PlantTray.NameOf(pile.Genome.Species), Numbers(pile.Genome), "× " + Whole(pile.Count)));
            }

            (model.StatusTone, model.StatusHeadline, model.StatusWords) =
                snapshot.Stored == 0 ? (StatusTone.Neutral, "Empty", "Use produce on it")
                : snapshot.Stored >= SeedStore.Capacity ? (StatusTone.Warning, "Full", string.Empty)
                : (StatusTone.Success, Whole(snapshot.Stored) + (snapshot.Stored == 1 ? " packet" : " packets"), string.Empty);
            return model;
        }

        private static string Numbers(in SeedGenome genome)
        {
            string text = $"Potency {Whole(genome.Potency)} · yield {Whole(genome.Yield)} · instability {Whole((int)Math.Round(genome.Instability))}";
            int genes = PlantTraits.Split(genome.Traits).Count;
            return genes == 0 ? text : text + " · " + Whole(genes) + (genes == 1 ? " gene" : " genes");
        }

        private static string Whole(int value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
