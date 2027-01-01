using System.Collections.Generic;
using SS3D.Systems.Substances;
using UnityEngine;
using Random = System.Random;

namespace SS3D.Systems.Botany
{
    /// <summary>What a tray's step takes out of its vessel.</summary>
    public struct TrayUse
    {
        public float WaterMl;
        public float NutrimentMl;
    }

    /// <summary>
    /// One 20-second step of a tray (botany.md §2; /tg/'s <c>hydroponics.dm</c> <c>process</c>). It changes the
    /// <see cref="TrayState"/> and returns what it used of the liquids.
    /// </summary>
    public static class GrowthRules
    {
        public const float StepSeconds = 20f;

        private const float LowWater = 10f;
        private const float ParasitePercent = 5f;
        private const float EmptyWeedPercent = 10f;
        private const float TakeoverPercent = 50f;
        private const int FlooredPotency = 30;
        private const int FlooredYield = 3;

        /// <summary>
        /// Steps <paramref name="tray"/>. <paramref name="contents"/> is what is in its vessel, water left out by
        /// <paramref name="chemistry"/>; <paramref name="neighbours"/> are the living plants around it.
        /// </summary>
        public static TrayUse Step(TrayState tray, bool lit, IReadOnlyList<MixtureEntry> contents, TrayChemistry chemistry,
            IReadOnlyList<SeedGenome> neighbours, IPlantSpecies species, Random random)
        {
            TrayUse use = default;
            if (tray.Alive)
            {
                tray.Age++;
                if (tray.Age < tray.Plant.Maturation)
                {
                    tray.LastProduce = tray.Age;
                }
            }

            // Without a living plant nothing eats: only what works on the tray itself, a killer or a poison, is used up.
            bool worked = React(tray, contents, chemistry, random);
            if (tray.Nutriment > 0f && (tray.Alive || worked))
            {
                use.NutrimentMl = Mathf.Min(1f, tray.Nutriment);
            }

            if (tray.Alive)
            {
                Live(tray, lit, ref use, neighbours, species, random);
            }
            else if (tray.Used && tray.Water > LowWater && tray.Nutriment > 0f && GenomeRules.Chance(random, EmptyWeedPercent))
            {
                tray.AddWeeds(1f);
            }

            if (!tray.Alive && tray.Weeds >= TrayState.MaxWeeds && GenomeRules.Chance(random, TakeoverPercent))
            {
                TakeOver(tray, species, random);
            }

            tray.Water = Mathf.Max(0f, tray.Water - use.WaterMl);
            tray.Nutriment = Mathf.Max(0f, tray.Nutriment - use.NutrimentMl);
            return use;
        }

        // The fertilisers and poisons in it, each while there is at least a mL. True when one worked on the tray itself.
        private static bool React(TrayState tray, IReadOnlyList<MixtureEntry> contents, TrayChemistry chemistry, Random random)
        {
            if (contents == null || chemistry == null)
            {
                return false;
            }

            bool worked = false;
            float health = 0f;
            for (int i = 0; i < contents.Count; i++)
            {
                float ml = contents[i].VolumeMl;
                if (ml < 1f || contents[i].Reagent == chemistry.Water)
                {
                    continue;
                }

                TrayReagentEffect effect = chemistry.EffectOf(contents[i].Reagent);
                worked |= effect.WorksOnTray;
                tray.AddWeeds(Some(effect.Weeds, random));
                tray.AddPests(Some(effect.Pests, random));
                tray.AddToxicity(Whole(effect.Toxicity * ml));
                health += Whole(effect.Health * ml);
                if (tray.Alive)
                {
                    tray.Plant.Potency += Whole(effect.Potency * ml);
                    tray.Plant.Yield += Whole(effect.Yield * ml);
                    tray.Plant.Instability += effect.Instability + effect.InstabilityPerMl * ml;
                    tray.Plant.Clamp();
                }
            }

            if (tray.Alive && health != 0f)
            {
                tray.Hurt(-health);
            }

            return worked;
        }

        private static void Live(TrayState tray, bool lit, ref TrayUse use, IReadOnlyList<SeedGenome> neighbours, IPlantSpecies species,
            Random random)
        {
            bool fungal = tray.Plant.Has(PlantTrait.FungalVitality);
            bool weedy = tray.Plant.Has(PlantTrait.WeedAdaptation);
            float hurt = 0f;
            if (tray.Nutriment <= 0f && !weedy)
            {
                hurt += GenomeRules.Roll(random, 1, 3);
            }

            if (!lit && !fungal)
            {
                hurt += 2f;
            }

            use.WaterMl = Mathf.Min(tray.Water, GenomeRules.Roll(random, 1, 6));
            float water = tray.Water - use.WaterMl;
            if (water <= LowWater && !fungal)
            {
                hurt += GenomeRules.Roll(random, 0, 1) + (water <= 0f ? GenomeRules.Roll(random, 0, 2) : 0);
            }
            else if (water > LowWater && tray.Nutriment > 0f)
            {
                hurt -= GenomeRules.Roll(random, 1, 2);
            }

            if (water > LowWater && tray.Nutriment > 0f)
            {
                if (GenomeRules.Chance(random, tray.Plant.WeedChance))
                {
                    tray.AddWeeds(tray.Plant.WeedRate);
                }
                else if (GenomeRules.Chance(random, ParasitePercent))
                {
                    tray.AddWeeds(1f);
                }
            }

            hurt += Poisoned(tray);
            hurt += Eaten(tray, random);
            if (tray.Weeds >= 5f && !weedy && tray.Plant.Yield > FlooredYield)
            {
                tray.Plant.Yield = Mathf.Max(FlooredYield, tray.Plant.Yield - GenomeRules.Roll(random, 1, 2));
            }

            if (tray.Age > tray.Plant.Lifespan)
            {
                hurt += GenomeRules.Roll(random, 1, 5);
            }

            tray.Hurt(hurt);
            if (!tray.Alive)
            {
                return;
            }

            for (int i = 0; neighbours != null && i < neighbours.Count; i++)
            {
                GenomeRules.Pollinate(ref tray.Plant, neighbours[i], random);
            }

            Mutate(tray, species, random);
            if (tray.Age > tray.Plant.Production && tray.Age - tray.LastProduce > tray.Plant.Production)
            {
                tray.Harvestable = true;
            }

            if (GenomeRules.Chance(random, ParasitePercent))
            {
                tray.AddPests(1f);
            }
        }

        private static float Poisoned(TrayState tray)
        {
            if (!tray.Toxic)
            {
                return 0f;
            }

            bool strong = tray.Toxicity >= 80f;
            tray.AddToxicity(strong ? -3f : -2f);
            return tray.Plant.Has(PlantTrait.ToxinResistance) ? 0f : strong ? 3f : 1f;
        }

        // Pests take potency, or feed a plant that eats them.
        private static float Eaten(TrayState tray, Random random)
        {
            if (tray.Pests < 4f)
            {
                return 0f;
            }

            bool swarming = tray.Pests >= 8f;
            if (tray.Plant.Has(PlantTrait.Carnivory))
            {
                tray.AddPests(-GenomeRules.Roll(random, 1, 2));
                return swarming ? -2f : -1f;
            }

            if (tray.Plant.Potency > FlooredPotency)
            {
                int lost = swarming ? GenomeRules.Roll(random, 2, 6) : GenomeRules.Roll(random, 1, 4);
                tray.Plant.Potency = Mathf.Max(FlooredPotency, tray.Plant.Potency - lost);
            }

            return 0f;
        }

        private static void Mutate(TrayState tray, IPlantSpecies species, Random random)
        {
            float instability = tray.Plant.Instability;
            if (instability >= GenomeRules.GainsGenesFrom && GenomeRules.Chance(random, instability - 75f))
            {
                GenomeRules.TryGainGene(ref tray.Plant, random);
            }

            if (instability >= GenomeRules.SpeciesMutatesFrom && GenomeRules.Chance(random, instability * 0.5f)
                && GenomeRules.TryMutateSpecies(ref tray.Plant, species, random))
            {
                tray.Sow(tray.Plant);
                tray.Weeds = 0f;
                return;
            }

            if (instability >= GenomeRules.DriftsFrom && GenomeRules.Chance(random, instability))
            {
                GenomeRules.Drift(ref tray.Plant, random, instability >= GenomeRules.DriftsFarFrom);
            }
        }

        // Weeds fill the tray and something wild comes up in it.
        private static void TakeOver(TrayState tray, IPlantSpecies species, Random random)
        {
            IReadOnlyList<ushort> wild = species.WildSpecies;
            if (wild == null || wild.Count == 0)
            {
                return;
            }

            tray.Sow(species.NewSeed(wild[random.Next(wild.Count)]));
            tray.Weeds = 0f;
            tray.Pests = 0f;
        }

        private static int Some(int most, Random random) =>
            most == 0 ? 0 : most > 0 ? GenomeRules.Roll(random, 1, most) : -GenomeRules.Roll(random, 1, -most);

        // /tg/ rounds each reagent's effect down to a whole number, toward zero.
        private static int Whole(float amount) => (int)amount;
    }
}
