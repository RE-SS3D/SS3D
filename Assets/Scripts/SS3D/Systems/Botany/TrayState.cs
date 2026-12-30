using UnityEngine;

namespace SS3D.Systems.Botany
{
    /// <summary>
    /// The server's record of a tray and what grows in it (botany.md §2). The liquids are the tray's vessel's; it copies them
    /// here for a step and takes out what the step used.
    /// </summary>
    public sealed class TrayState
    {
        public const float MaxWater = 100f;
        public const float MaxNutriment = 20f;
        public const float MaxWeeds = 10f;
        public const float MaxPests = 10f;
        public const float MaxToxicity = 100f;

        /// <summary>From here on what is in it poisons the plant, and the alert light is on.</summary>
        public const float ToxicFrom = 40f;

        /// <summary>What grows in it, or none.</summary>
        public SeedGenome Plant;

        public bool Dead;
        public bool Harvestable;

        /// <summary>A graft was already cut from this plant.</summary>
        public bool Grafted;

        /// <summary>Something has grown in it. Weeds come up only from then on, so an unused tray stays ready for a first plant.</summary>
        public bool Used;

        /// <summary>Steps since it was planted, and its age when it last bore.</summary>
        public int Age;
        public int LastProduce;

        public float Health;
        public float Weeds;
        public float Pests;
        public float Toxicity;

        public float Water;
        public float Nutriment;

        public bool HasPlant => !Plant.IsNone;

        public bool Alive => HasPlant && !Dead;

        public bool Toxic => Toxicity >= ToxicFrom;

        /// <summary>Puts a new plant in: young, and as healthy as it gets.</summary>
        public void Sow(SeedGenome seed)
        {
            seed.Clamp();
            Plant = seed;
            Used = true;
            Dead = false;
            Harvestable = false;
            Grafted = false;
            Age = 1;
            LastProduce = 1;
            Health = seed.Endurance;
        }

        /// <summary>Takes the plant out, dead or alive. The tray keeps the rest.</summary>
        public void Uproot()
        {
            Plant = default;
            Dead = false;
            Harvestable = false;
            Grafted = false;
            Age = 0;
            LastProduce = 0;
            Health = 0f;
        }

        /// <summary>After a harvest: a perennial starts on its next, anything else is used up.</summary>
        public void Harvested()
        {
            if (!Plant.Has(PlantTrait.PerennialGrowth))
            {
                Uproot();
                return;
            }

            Harvestable = false;
            LastProduce = Age;
        }

        public void Hurt(float health)
        {
            Health = Mathf.Clamp(Health - health, 0f, Plant.Endurance);
            if (Alive && Health <= 0f)
            {
                Die();
            }
        }

        public void Die()
        {
            Dead = true;
            Harvestable = false;
            Health = 0f;
            Pests = 0f;
            AddWeeds(1f);
        }

        /// <summary>Fresh water thins what is toxic by a quarter of what went in.</summary>
        public void Watered(float volumeMl) => AddToxicity(-volumeMl * 0.25f);

        public void AddWeeds(float amount) => Weeds = Mathf.Clamp(Weeds + amount, 0f, MaxWeeds);

        public void AddPests(float amount) => Pests = Mathf.Clamp(Pests + amount, 0f, MaxPests);

        public void AddToxicity(float amount) => Toxicity = Mathf.Clamp(Toxicity + amount, 0f, MaxToxicity);

        /// <summary>Which of <paramref name="stages"/> growing looks it has reached, from 0.</summary>
        public int Stage(int stages) =>
            Mathf.Clamp(Mathf.RoundToInt(Age / (float)Mathf.Max(1, Plant.Maturation) * stages), 1, stages) - 1;

        /// <summary>The lights on it (botany.md §2).</summary>
        public TrayLights Lights()
        {
            TrayLights lights = TrayLights.None;
            if (Water <= 10f)
            {
                lights |= TrayLights.Thirsty;
            }

            if (Nutriment <= 2f)
            {
                lights |= TrayLights.Hungry;
            }

            if (Weeds >= 5f || Pests >= 5f || Toxic)
            {
                lights |= TrayLights.Alert;
            }

            if (HasPlant && Health <= Plant.Endurance * 0.5f)
            {
                lights |= TrayLights.Unhealthy;
            }

            return Harvestable ? lights | TrayLights.Ready : lights;
        }
    }

    [System.Flags]
    public enum TrayLights : byte
    {
        None = 0,
        Thirsty = 1,
        Hungry = 2,
        Unhealthy = 4,
        Alert = 8,
        Ready = 16,
    }
}
