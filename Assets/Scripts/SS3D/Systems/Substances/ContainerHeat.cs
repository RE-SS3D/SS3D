using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// A container's heat in real joules (2026-12_matter-model.md, phase 2). Its temperature is its heat over its heat
    /// capacity: the contents' liquid heat capacity, mole for mole, plus the vessel's own. It trades heat with its cell's air
    /// by Newton's law of cooling, through a conductance that grows with the vessel's surface. Pure, so EditMode tests can
    /// check it without a network.
    /// </summary>
    public static class ContainerHeat
    {
        /// <summary>
        /// J/K the vessel itself holds per mL it can hold: glass, at 0.84 J/(g·K) and about 0.35 g per mL of a beaker. A 500 mL
        /// beaker takes up as much heat as 36 mL of water; it is what lets the same reaction warm a vial more than a beaker.
        /// </summary>
        public const float VesselHeatCapacityPerMl = 0.3f;

        /// <summary>
        /// W/K a <see cref="ReferenceCapacityMl"/> vessel trades with the air: a full 100 mL mug of water (448 J/K with its
        /// vessel) settles at the 5 % a second containers settled at before phase 2.
        /// </summary>
        public const float ReferenceConductance = 22.4f;

        public const float ReferenceCapacityMl = 100f;

        /// <summary>Kelvin off its air at which a container stops trading heat and sleeps, settling the rest at once.</summary>
        public const float SleepKelvin = 1f;

        /// <summary>The coldest a container gets: what a flash-freeze can't take, the cosmic background.</summary>
        public const float ColdestKelvin = 2.7f;

        /// <summary>The contents' heat capacity in J/K: each reagent's moles times its liquid heat capacity.</summary>
        public static float ContentsHeatCapacity(IReadOnlyList<MixtureEntry> entries, ReagentRegistry registry)
        {
            float capacity = 0f;
            if (registry == null)
            {
                return capacity;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                capacity += HeatCapacityOf(registry, entries[i].Reagent, entries[i].VolumeMl);
            }

            return capacity;
        }

        /// <summary>The heat capacity of <paramref name="volumeMl"/> of one reagent, in J/K; 0 for one the registry lacks.</summary>
        public static float HeatCapacityOf(ReagentRegistry registry, ushort reagent, float volumeMl)
        {
            return registry != null && registry.TryGet(reagent, out ReagentDefinition definition)
                ? definition.VolumeMlToMoles(volumeMl) * definition.LiquidHeatCapacity
                : 0f;
        }

        public static float VesselHeatCapacity(float capacityMl) => Mathf.Max(0f, capacityMl) * VesselHeatCapacityPerMl;

        /// <summary>W/K a vessel of <paramref name="capacityMl"/> trades with the air: by its surface, the 2/3 power of its size.</summary>
        public static float Conductance(float capacityMl) =>
            ReferenceConductance * Mathf.Pow(Mathf.Max(capacityMl, 1f) / ReferenceCapacityMl, 2f / 3f);

        /// <summary>
        /// Joules that flow from the container to the air in <paramref name="deltaTime"/> seconds (negative: into the
        /// container). Solved exactly for two bodies, so it never carries either past their shared temperature, however
        /// small the air's heat capacity.
        /// </summary>
        public static float ExchangeJoules(
            float containerKelvin,
            float containerCapacity,
            float airKelvin,
            float airCapacity,
            float conductance,
            float deltaTime)
        {
            if (containerCapacity <= 0f || airCapacity <= 0f || conductance <= 0f || deltaTime <= 0f)
            {
                return 0f;
            }

            float rate = conductance * (1f / containerCapacity + 1f / airCapacity);
            return SettleJoules(containerKelvin, containerCapacity, airKelvin, airCapacity) * (1f - Mathf.Exp(-rate * deltaTime));
        }

        /// <summary>Joules from the container to the air that bring both to their shared temperature.</summary>
        public static float SettleJoules(float containerKelvin, float containerCapacity, float airKelvin, float airCapacity)
        {
            if (containerCapacity <= 0f || airCapacity <= 0f)
            {
                return 0f;
            }

            return (containerKelvin - airKelvin) * containerCapacity * airCapacity / (containerCapacity + airCapacity);
        }
    }
}
