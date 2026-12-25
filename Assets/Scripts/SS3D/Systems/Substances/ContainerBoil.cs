using System.Collections.Generic;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// What an open vessel loses to the air over it (2026-12_matter-model.md Decision 71): what is above its boiling point boils
    /// off as on a floor, at the floor's rate, at most what its heat above that point turns to vapour. One with no gas form goes
    /// to the structure. What is a gas at room temperature stays dissolved (chemistry §2), but for a can opened under pressure:
    /// canned air vents.
    /// </summary>
    internal static class ContainerBoil
    {
        /// <summary>Server: whether <paramref name="reagent"/> stays in an open vessel though it is a gas at room temperature.</summary>
        public static bool StaysDissolved(SubstanceContainer vessel, ReagentDefinition reagent) =>
            vessel.StartsOpen && !reagent.IsLiquidAtRoomTemperature;

        public static void Off(SubstanceContainer vessel, ReagentRegistry registry, MatterLedger ledger, MatterSite air, float seconds)
        {
            if (registry == null || vessel.HeatCapacity <= 0f)
            {
                return;
            }

            // Last first: one that boils away whole drops out of the list.
            IReadOnlyList<MixtureEntry> mix = vessel.Entries;
            for (int i = mix.Count - 1; i >= 0; i--)
            {
                MixtureEntry entry = mix[i];
                float kelvin = vessel.HeatJoules / vessel.HeatCapacity;
                if (!registry.TryGet(entry.Reagent, out ReagentDefinition reagent) || kelvin <= reagent.BoilingPointKelvin
                    || StaysDissolved(vessel, reagent))
                {
                    continue;
                }

                float rate = reagent.VolumeMlToMoles((MatterPhase.BoilShare * entry.VolumeMl + MatterPhase.BoilLitres * 1000f) * seconds);
                float moles = MatterPhase.BoilMoles(rate, kelvin, reagent.BoilingPointKelvin, vessel.HeatCapacity, reagent.LatentHeatOfVaporisation);
                MatterPhase.Boil(ledger, vessel.Site, reagent.HasGasForm ? air : MatterSite.External(MatterAccount.Structure), entry.Reagent,
                    moles, reagent.BoilingPointKelvin, reagent.LatentHeatOfVaporisation);
            }
        }
    }
}
