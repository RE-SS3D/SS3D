using SS3D.Logging;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// Server: what a bad mix in a container does (chemistry §6, Decision 20). Gas release, ignition and flash-freeze act on the
    /// cell's air through <see cref="ICellAir"/>; a small blast is the blast model's, which listens to
    /// <see cref="SubstanceContainer.HazardOccurred"/>; foam waits for the chemistry gameplay plan.
    /// </summary>
    internal static class ContainerHazards
    {
        public static void Raise(SubstanceContainer container, HazardKind hazard) => Raise(container, hazard, container.transform.position);

        /// <param name="position">Where it happens, when that is not where the container is: a held one can poke into a wall.</param>
        public static void Raise(SubstanceContainer container, HazardKind hazard, Vector3 position)
        {
            if (hazard == HazardKind.None)
            {
                return;
            }

            ICellAir air = SubstanceContainer.CellAir;
            switch (hazard)
            {
                case HazardKind.GasRelease:
                    ReleaseGases(container, air, position);
                    break;
                case HazardKind.Ignition:
                    air?.ExposeFlame(position, SubstanceConstants.FlameKelvin);
                    break;
                case HazardKind.FlashFreeze:
                    FlashFreeze(container, air, position);
                    break;
            }

            SubstanceContainer.RaiseHazardOccurred(container, hazard, position);
            Log.Information(container, "Substance hazard {hazard} at {pos}", Logs.Generic, hazard, position);
        }

        // What in the mix has a gas form goes into the cell's air through the ledger, at the mix's temperature; the heat
        // between the liquid that left and the gas that arrives is the structure's (Decision 67). Last first, as each leaves.
        private static void ReleaseGases(SubstanceContainer container, ICellAir air, Vector3 position)
        {
            ReagentRegistry registry = SubstanceContainer.Registry;
            MatterLedger ledger = SubstanceContainer.Ledger;
            if (air == null || registry == null || ledger == null || container.LedgerSlot < 0 || !air.TryGetSite(position, out MatterSite cell))
            {
                return;
            }

            var entries = container.Entries;
            float kelvin = container.TemperatureKelvin;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                MixtureEntry entry = entries[i];
                if (registry.TryGet(entry.Reagent, out ReagentDefinition definition) && definition.HasGasForm)
                {
                    ledger.TransferNow(container.Site, cell, entry.Reagent, definition.VolumeMlToMoles(entry.VolumeMl), kelvin);
                }
            }
        }

        // The mix bursts into frost, taking SubstanceConstants.FlashFreezeJoulesPerMl from its own heat and as much from the
        // cell's air: an endothermic burst, so the heat goes into the reaction, not anywhere else.
        private static void FlashFreeze(SubstanceContainer container, ICellAir air, Vector3 position)
        {
            MatterLedger ledger = SubstanceContainer.Ledger;
            if (ledger == null || container.LedgerSlot < 0)
            {
                return;
            }

            float joules = SubstanceConstants.FlashFreezeJoulesPerMl * container.CurrentVolumeMl;
            ledger.HeatNow(container.Site, MatterSite.External(MatterAccount.Structure), joules);
            if (air != null && air.TryGetSite(position, out MatterSite cell))
            {
                ledger.HeatNow(cell, MatterSite.External(MatterAccount.Structure), joules);
            }
        }
    }
}
