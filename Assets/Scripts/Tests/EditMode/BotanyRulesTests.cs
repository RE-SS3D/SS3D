using System;
using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Botany;
using SS3D.Systems.Substances;
using UnityEditor;
using Random = System.Random;

namespace SS3D.Tests.EditMode
{
    /// <summary>Growth and genetics (botany.md §2, §5, §6) on plain state, without a tray object.</summary>
    public sealed class BotanyRulesTests
    {
        private const ushort Wheat = 1;
        private const ushort Meatwheat = 2;
        private const ushort Mushroom = 3;

        private static readonly MixtureEntry[] Nothing = Array.Empty<MixtureEntry>();
        private static readonly SeedGenome[] Alone = Array.Empty<SeedGenome>();

        private sealed class Crops : IPlantSpecies
        {
            public SeedGenome NewSeed(ushort species) => new()
            {
                Species = species, Potency = 10, Yield = 4, Maturation = 6, Production = 6, Lifespan = 25, Endurance = 15,
                Instability = 5f, WeedRate = 1, WeedChance = 5,
                Traits = species == Mushroom ? PlantTrait.FungalVitality : PlantTrait.None,
                Reagents = new[] { new ReagentGene(species, 0.1f) },
            };

            public IReadOnlyList<ushort> MutationsOf(ushort species) => species == Wheat ? new[] { Meatwheat } : Array.Empty<ushort>();

            public PlantTrait GraftGeneOf(ushort species) => PlantTrait.PerennialGrowth;

            public IReadOnlyList<ushort> WildSpecies { get; } = new[] { Mushroom };
        }

        private readonly Crops _crops = new();

        private TrayState Planted(ushort species = Wheat)
        {
            var tray = new TrayState { Water = 100f, Nutriment = 20f };
            tray.Sow(_crops.NewSeed(species));
            return tray;
        }

        private static TrayChemistry Chemistry()
        {
            var registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>("Assets/Content/Systems/Substances/CoreReagentRegistry.asset");
            registry.Initialize();
            return new TrayChemistry(registry);
        }

        private void Step(TrayState tray, Random random, bool lit = true) =>
            GrowthRules.Step(tray, lit, Nothing, null, Alone, _crops, random);

        [Test]
        public void ATendedPlantBearsAfterItsMaturationAndProduction()
        {
            TrayState tray = Planted();
            var random = new Random(1);
            int steps = 0;
            while (!tray.Harvestable && steps < 40)
            {
                tray.Water = 100f;
                tray.Nutriment = 20f;
                Step(tray, random);
                steps++;
            }

            Assert.AreEqual(tray.Plant.FirstHarvestAge, steps, 1f);
            Assert.IsTrue(tray.Alive);
        }

        [Test]
        public void ANeglectedPlantDies()
        {
            TrayState tray = Planted();
            tray.Water = 0f;
            tray.Nutriment = 0f;
            var random = new Random(2);
            for (int i = 0; i < 20 && tray.Alive; i++)
            {
                Step(tray, random);
            }

            Assert.IsTrue(tray.Dead);
            Assert.IsFalse(tray.Harvestable);
        }

        [Test]
        public void DarknessKillsWheatAndNotAMushroom()
        {
            // Watered and fed throughout, so only the light differs.
            foreach ((ushort species, bool lit, bool lives) in new[] { (Wheat, false, false), (Wheat, true, true), (Mushroom, false, true) })
            {
                TrayState tray = Planted(species);
                tray.Plant.Lifespan = 100;
                var random = new Random(3);
                for (int i = 0; i < 90 && tray.Alive; i++)
                {
                    tray.Water = 100f;
                    tray.Nutriment = 20f;
                    Step(tray, random, lit);
                }

                Assert.AreEqual(lives, tray.Alive, $"species {species}, lit {lit}");
            }
        }

        [Test]
        public void AnEmptyTrayKeepsItsFertiliser_AndAPlantEatsIt()
        {
            TrayChemistry chemistry = Chemistry();
            var tray = new TrayState { Water = 100f, Nutriment = 20f };
            MixtureEntry[] starter = { new(chemistry.Starter, 20f) };
            var random = new Random(12);
            for (int i = 0; i < 10; i++)
            {
                TrayUse idle = GrowthRules.Step(tray, true, starter, chemistry, Alone, _crops, random);
                Assert.AreEqual(0f, idle.NutrimentMl);
            }

            Assert.AreEqual(20f, tray.Nutriment);
            tray.Sow(_crops.NewSeed(Wheat));
            int potency = tray.Plant.Potency;
            TrayUse use = GrowthRules.Step(tray, true, starter, chemistry, Alone, _crops, random);
            Assert.AreEqual(1f, use.NutrimentMl);
            Assert.Greater(tray.Plant.Potency, potency, "and it is a fertiliser");
        }

        [Test]
        public void AnUnusedTrayStaysClean_AndOneThatWasPlantedGrowsWeeds()
        {
            TrayChemistry chemistry = Chemistry();
            MixtureEntry[] starter = { new(chemistry.Starter, 20f) };
            foreach (bool used in new[] { false, true })
            {
                var tray = new TrayState { Water = 100f, Nutriment = 20f };
                if (used)
                {
                    tray.Sow(_crops.NewSeed(Wheat));
                    tray.Uproot();
                }

                var random = new Random(14);
                float weeds = 0f;
                for (int i = 0; i < 200; i++)
                {
                    GrowthRules.Step(tray, true, starter, chemistry, Alone, _crops, random);
                    weeds = Math.Max(weeds, tray.Weeds);
                }

                Assert.AreEqual(used, weeds > 0f, $"used {used}");
                Assert.AreEqual(used, tray.HasPlant, "over an hour later, something wild took only the neglected one");
            }
        }

        [Test]
        public void AKillerWorksInAnEmptyTray_AndIsUsedUp()
        {
            TrayChemistry chemistry = Chemistry();
            var tray = new TrayState { Water = 100f, Nutriment = 20f, Pests = 8f };
            MixtureEntry[] killer = { new(chemistry.Registry.IndexOf("pest_killer"), 20f) };
            var random = new Random(13);
            for (int i = 0; i < 2; i++)
            {
                Assert.AreEqual(1f, GrowthRules.Step(tray, true, killer, chemistry, Alone, _crops, random).NutrimentMl);
            }

            Assert.Less(tray.Pests, 8f);
            Assert.IsTrue(tray.Toxic);
            Assert.AreEqual(TrayLights.Alert, tray.Lights());
        }

        [Test]
        public void AStepDrinksAndFeedsWithinItsLimits()
        {
            TrayState tray = Planted();
            TrayUse use = GrowthRules.Step(tray, true, Nothing, null, Alone, _crops, new Random(4));
            Assert.That(use.WaterMl, Is.InRange(1f, 6f));
            Assert.AreEqual(1f, use.NutrimentMl);
            Assert.AreEqual(100f - use.WaterMl, tray.Water, 1e-4f);
        }

        [Test]
        public void APerennialBearsAgainAndAnythingElseIsUsedUp()
        {
            TrayState once = Planted();
            once.Harvestable = true;
            once.Harvested();
            Assert.IsFalse(once.HasPlant);

            TrayState again = Planted();
            again.Plant.Traits |= PlantTrait.PerennialGrowth;
            again.Age = 13;
            again.Harvestable = true;
            again.Harvested();
            Assert.IsTrue(again.Alive);
            Assert.IsFalse(again.Harvestable);
            Assert.AreEqual(13, again.LastProduce);
        }

        [Test]
        public void WeedsTakeOverAnEmptyTray()
        {
            var tray = new TrayState { Water = 100f, Nutriment = 20f, Weeds = 10f };
            var random = new Random(5);
            for (int i = 0; i < 30 && !tray.HasPlant; i++)
            {
                Step(tray, random);
            }

            Assert.AreEqual(Mushroom, tray.Plant.Species);
            Assert.AreEqual(0f, tray.Weeds);
        }

        [Test]
        public void NumbersStayWithinTheirLimitsHoweverFarTheyDrift()
        {
            SeedGenome genome = _crops.NewSeed(Wheat);
            var random = new Random(6);
            for (int i = 0; i < 500; i++)
            {
                GenomeRules.Drift(ref genome, random, true);
                Assert.That(genome.Potency, Is.InRange(0, 100));
                Assert.That(genome.Yield, Is.InRange(0, 10));
                Assert.That(genome.Production, Is.InRange(1, 10));
                Assert.That(genome.Endurance, Is.InRange(10, 100));
                Assert.That(genome.Instability, Is.InRange(0f, 100f));
            }
        }

        [Test]
        public void SymbioticResilienceStopsDrift()
        {
            SeedGenome genome = _crops.NewSeed(Wheat);
            genome.Traits |= PlantTrait.SymbioticResilience;
            SeedGenome before = genome;
            GenomeRules.Drift(ref genome, new Random(7), true);
            Assert.AreEqual(before.Potency, genome.Potency);
            Assert.AreEqual(before.Lifespan, genome.Lifespan);
        }

        [Test]
        public void AMutationKeepsItsGenesAndHalvesItsInstability()
        {
            SeedGenome genome = _crops.NewSeed(Wheat);
            genome.Instability = 80f;
            genome.Traits = PlantTrait.SlipperySkin | PlantTrait.SoilLover;
            Assert.IsTrue(GenomeRules.TryMutateSpecies(ref genome, _crops, new Random(8)));
            Assert.AreEqual(Meatwheat, genome.Species);
            Assert.AreEqual(40f, genome.Instability);
            Assert.AreEqual(PlantTrait.SlipperySkin, genome.Traits);
        }

        [Test]
        public void ProsophobicInclinationAndADeadEndRefuseToMutate()
        {
            SeedGenome genome = _crops.NewSeed(Wheat);
            genome.Traits |= PlantTrait.ProsophobicInclination;
            Assert.IsFalse(GenomeRules.TryMutateSpecies(ref genome, _crops, new Random(9)));
            SeedGenome end = _crops.NewSeed(Meatwheat);
            Assert.IsFalse(GenomeRules.TryMutateSpecies(ref end, _crops, new Random(9)));
        }

        [Test]
        public void PollinationMovesTowardTheNeighbourAndLeavesTheNeighbourAlone()
        {
            SeedGenome genome = _crops.NewSeed(Wheat);
            genome.Instability = 20f;
            SeedGenome neighbour = _crops.NewSeed(Mushroom);
            neighbour.Potency = 90;
            neighbour.Yield = 10;
            ReagentGene[] own = genome.Reagents;
            var random = new Random(10);
            for (int i = 0; i < 20; i++)
            {
                genome.Instability = 20f;
                GenomeRules.Pollinate(ref genome, neighbour, random);
            }

            Assert.Greater(genome.Potency, 60);
            Assert.GreaterOrEqual(genome.Yield, 9, "a difference of one is too small to close by half");
            Assert.AreEqual(2, genome.Reagents.Length, "it takes up the neighbour's reagent once");
            Assert.AreEqual(1, own.Length);
        }

        [Test]
        public void AGraftPassesItsGeneAndOnlyWhatIsBetter()
        {
            SeedGenome genome = _crops.NewSeed(Wheat);
            SeedGenome donor = _crops.NewSeed(Mushroom);
            donor.Yield = 10;
            donor.Endurance = 10;
            donor.Production = 3;
            GenomeRules.ApplyGraft(ref genome, donor, PlantTrait.PerennialGrowth);
            Assert.IsTrue(genome.Has(PlantTrait.PerennialGrowth));
            Assert.AreEqual(8, genome.Yield);
            Assert.AreEqual(15, genome.Endurance);
            Assert.AreEqual(4, genome.Production);
        }

        [Test]
        public void ShearsCutAGeneAndNotAPlantType()
        {
            SeedGenome genome = _crops.NewSeed(Mushroom);
            genome.Traits |= PlantTrait.SlipperySkin;
            Assert.IsTrue(GenomeRules.TryShear(ref genome, PlantTrait.SlipperySkin));
            Assert.IsFalse(GenomeRules.TryShear(ref genome, PlantTrait.SlipperySkin));
            Assert.IsFalse(GenomeRules.TryShear(ref genome, PlantTrait.FungalVitality));
        }

        [Test]
        public void APlantHasOneGlowAndOneType()
        {
            Assert.IsFalse(PlantTraits.CanAdd(PlantTrait.GreenGlow, PlantTrait.YellowGlow));
            Assert.IsFalse(PlantTraits.CanAdd(PlantTrait.FungalVitality, PlantTrait.WeedAdaptation));
            Assert.IsTrue(PlantTraits.CanAdd(PlantTrait.GreenGlow, PlantTrait.SlipperySkin));
        }

        [Test]
        public void AHarvestGivesTheYieldAndLessOfASoilLoverInWater()
        {
            SeedGenome genome = _crops.NewSeed(Wheat);
            genome.Yield = 10;
            Assert.AreEqual(10, GenomeRules.Harvest(genome, false, _crops, new Random(11)).Count);
            genome.Traits |= PlantTrait.SoilLover;
            Assert.AreEqual(10, GenomeRules.Harvest(genome, true, _crops, new Random(11)).Count);
            List<SeedGenome> uprooted = GenomeRules.Harvest(genome, false, _crops, new Random(11));
            Assert.AreEqual(7, uprooted.Count);
            Assert.Less(uprooted[0].Potency, genome.Potency);
        }

        [Test]
        public void PotencyFillsProduceAndDensifiedChemicalsDoubleIt()
        {
            SeedGenome genome = _crops.NewSeed(Wheat);
            genome.Potency = 50;
            Assert.AreEqual(5f, GenomeRules.ReagentMl(genome, genome.Reagents[0]));
            genome.Traits |= PlantTrait.DensifiedChemicals;
            Assert.AreEqual(10f, GenomeRules.ReagentMl(genome, genome.Reagents[0]));
            genome.Potency = 0;
            Assert.AreEqual(1f, GenomeRules.ReagentMl(genome, genome.Reagents[0]));
        }

        [Test]
        public void EveryReagentInTheTrayTableExists()
        {
            ReagentRegistry registry = Chemistry().Registry;
            foreach (string id in TrayChemistry.AuthoredIds)
            {
                Assert.AreNotEqual(ReagentRegistry.None, registry.IndexOf(id), id);
            }
        }
    }
}
