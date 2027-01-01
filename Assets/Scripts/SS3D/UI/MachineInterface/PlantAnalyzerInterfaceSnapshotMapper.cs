using System.Globalization;
using SS3D.Systems.Botany;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>The plant analyzer's words. What is wrong in a tray is judged by the limits its own lights use (<see cref="TrayState.Lights"/>).</summary>
    public static class PlantAnalyzerInterfaceSnapshotMapper
    {
        public static PlantAnalyzerInterfaceViewModel ToViewModel(PlantAnalyzerInterfaceSnapshot snapshot)
        {
            SeedGenome genome = snapshot.Genome;
            string crop = PlantTray.NameOf(genome.Species);
            bool tray = snapshot.Kind == PlantAnalyzerSubjectKind.Tray;
            var model = new PlantAnalyzerInterfaceViewModel
            {
                HasPlant = !genome.IsNone,
                IsTray = tray,
                Reagents = snapshot.Reagents ?? System.Array.Empty<DispenserReagentRow>(),
                Subtitle = (genome.IsNone ? "Tray" : snapshot.Kind switch
                {
                    PlantAnalyzerSubjectKind.Tray => crop,
                    PlantAnalyzerSubjectKind.Seeds => crop + " seeds",
                    PlantAnalyzerSubjectKind.Graft => crop + " graft",
                    _ => crop + " produce",
                }) + (snapshot.Live ? string.Empty : " · last reading"),
            };

            if (model.HasPlant)
            {
                AddNumbers(model, genome);
                foreach (PlantTrait gene in PlantTraits.Split(genome.Traits))
                {
                    model.Genes.Add(PlantTraits.NameOf(gene));
                }

                AddMutations(model, genome);
            }

            if (tray)
            {
                AddTray(model, snapshot);
            }

            (model.StatusTone, model.StatusHeadline, model.StatusWords) = tray
                ? JudgeTray(snapshot)
                : genome.Instability >= GenomeRules.DriftsFrom
                    ? (StatusTone.Warning, "Unstable", "Its numbers drift as it grows")
                    : (StatusTone.Neutral, "Stable", string.Empty);
            return model;
        }

        private static (StatusTone Tone, string Headline, string Words) JudgeTray(in PlantAnalyzerInterfaceSnapshot snapshot)
        {
            if (snapshot.Dead)
            {
                return (StatusTone.Danger, "Dead", "Clear it out");
            }

            var state = new TrayState
            {
                Plant = snapshot.Genome,
                Harvestable = snapshot.Ready,
                Health = snapshot.Health,
                Water = snapshot.Water,
                Nutriment = snapshot.Nutriment,
                Weeds = snapshot.Weeds,
                Pests = snapshot.Pests,
                Toxicity = snapshot.Toxicity,
            };
            TrayLights lights = state.Lights();
            string wants = (lights & TrayLights.Thirsty) != 0 ? "Wants water"
                : (lights & TrayLights.Hungry) != 0 ? "Wants nutriment"
                : snapshot.Pests >= 5f ? "Pests"
                : snapshot.Weeds >= 5f ? "Weeds"
                : state.Toxic ? "Toxic"
                : string.Empty;
            if ((lights & TrayLights.Unhealthy) != 0)
            {
                return (StatusTone.Danger, "Ailing", wants);
            }

            if (snapshot.Ready)
            {
                return (StatusTone.Success, "Ready", wants.Length > 0 ? wants : "Harvest it");
            }

            if (wants.Length > 0)
            {
                return (StatusTone.Warning, wants, string.Empty);
            }

            return snapshot.Genome.IsNone ? (StatusTone.Neutral, "Empty", "Nothing planted") : (StatusTone.Success, "Growing", string.Empty);
        }

        private static void AddNumbers(PlantAnalyzerInterfaceViewModel model, in SeedGenome genome)
        {
            model.Numbers.Add(("Potency", Whole(genome.Potency)));
            model.Numbers.Add(("Yield", Whole(genome.Yield)));
            model.Numbers.Add(("Instability", Whole(genome.Instability)));
            model.Numbers.Add(("Endurance", Whole(genome.Endurance)));
            model.Numbers.Add(("First harvest", Minutes(genome.FirstHarvestAge)));
            model.Numbers.Add(("Next harvests", genome.Has(PlantTrait.PerennialGrowth) ? "every " + Minutes(genome.Production) : "none"));
            model.Numbers.Add(("Lifespan", Minutes(genome.Lifespan)));
            model.Numbers.Add(("Weeds", genome.WeedRate + " at " + genome.WeedChance + "%"));
        }

        // What GenomeRules.TryMutateSpecies can turn it into. Every peer has the catalog, so only the crop's id is sent.
        private static void AddMutations(PlantAnalyzerInterfaceViewModel model, in SeedGenome genome)
        {
            if (PlantCatalog.Instance == null || genome.Has(PlantTrait.ProsophobicInclination))
            {
                return;
            }

            foreach (ushort into in PlantCatalog.Instance.MutationsOf(genome.Species))
            {
                model.Mutations.Add(PlantTray.NameOf(into));
            }
        }

        private static void AddTray(PlantAnalyzerInterfaceViewModel model, in PlantAnalyzerInterfaceSnapshot snapshot)
        {
            if (model.HasPlant)
            {
                model.Tray.Add(("Age", Minutes(snapshot.Age)));
                model.Tray.Add(("Health", Of(snapshot.Health, snapshot.Genome.Endurance)));
            }

            model.Tray.Add(("Water", Of(snapshot.Water, TrayState.MaxWater)));
            model.Tray.Add(("Nutriment", Of(snapshot.Nutriment, TrayState.MaxNutriment)));
            model.Tray.Add(("Weeds", Of(snapshot.Weeds, TrayState.MaxWeeds)));
            model.Tray.Add(("Pests", Of(snapshot.Pests, TrayState.MaxPests)));
            model.Tray.Add(("Toxicity", Of(snapshot.Toxicity, TrayState.MaxToxicity)));
        }

        private static string Whole(float value) => Mathf.RoundToInt(value).ToString(CultureInfo.InvariantCulture);

        private static string Of(float value, float most) => Whole(value) + " / " + Whole(most);

        private static string Minutes(int steps) =>
            (steps * GrowthRules.StepSeconds / 60f).ToString("0.#", CultureInfo.InvariantCulture) + " min";
    }
}
