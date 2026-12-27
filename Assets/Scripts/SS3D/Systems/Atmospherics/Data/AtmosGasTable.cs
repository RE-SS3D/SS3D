using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// Atmos's per-gas arrays, read from the reagents with a gas form (2026-12_matter-model.md Decision 5): a gas's slot is its
    /// gas index in the <see cref="ReagentRegistry"/>. The core six keep the slots <see cref="AtmosConstants"/> names, so
    /// the registry lists them first, in that order.
    /// </summary>
    public static class AtmosGasTable
    {
        /// <summary>The reagent ids of <see cref="AtmosConstants.Oxygen"/> to <see cref="AtmosConstants.TobaccoSmoke"/>, by slot.</summary>
        public static readonly string[] CoreReagentIds = { "oxygen", "nitrogen", "carbon_dioxide", "plasma", "water", "tobacco_smoke" };

        /// <summary>The slots the simulation iterates: every gas, and at least the core six.</summary>
        public static int SlotCount(ReagentRegistry registry) =>
            Mathf.Clamp(Mathf.Max(GasDefaults.CoreGasCount, registry.Gases.Count), 1, AtmosConstants.MaxGasTypes);

        /// <summary>False, with what is wrong, when a core gas isn't in the slot atmos's code reads it from.</summary>
        public static bool CoreSlotsMatch(ReagentRegistry registry, out string problem)
        {
            for (int slot = 0; slot < CoreReagentIds.Length; slot++)
            {
                ReagentDefinition gas = registry.GetGas(slot);
                if (gas == null || gas.Id != CoreReagentIds[slot])
                {
                    problem = $"gas slot {slot} is {(gas != null ? gas.Id : "empty")}, not {CoreReagentIds[slot]}";
                    return false;
                }
            }

            problem = null;
            return true;
        }

        public static float[] SpecificHeats(ReagentRegistry registry)
        {
            var heats = new float[AtmosConstants.MaxGasTypes];
            for (int slot = 0; slot < registry.Gases.Count; slot++)
                heats[slot] = registry.Gases[slot].GasHeatCapacity;

            return heats;
        }

        public static float[] MolarMasses(ReagentRegistry registry)
        {
            var masses = new float[AtmosConstants.MaxGasTypes];
            for (int slot = 0; slot < registry.Gases.Count; slot++)
                masses[slot] = registry.Gases[slot].MolarMass;

            return masses;
        }

        /// <summary>A bit per slot of a gas the scrubbers' Toxins setting takes.</summary>
        public static ulong ToxicGases(ReagentRegistry registry)
        {
            ulong toxic = 0UL;
            for (int slot = 0; slot < registry.Gases.Count; slot++)
            {
                if (registry.Gases[slot].GasForm.IsToxic)
                    toxic |= 1UL << slot;
            }

            return toxic;
        }

        /// <summary>A bit per slot of a gas that turns back into its liquid (Decision 74).</summary>
        public static ulong CondensingGases(ReagentRegistry registry)
        {
            ulong condenses = 0UL;
            for (int slot = 0; slot < registry.Gases.Count; slot++)
            {
                if (registry.Gases[slot].GasForm.Condenses)
                    condenses |= 1UL << slot;
            }

            return condenses;
        }

        /// <summary>A gas's short name on panels and views, or null for an empty slot.</summary>
        public static string Symbol(ReagentRegistry registry, int slot) => registry != null ? registry.GetGas(slot)?.Symbol : null;
    }
}
