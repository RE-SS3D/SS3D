using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// The air around a container, as substances sees it: its temperature, its heat capacity and its site in the exchange
    /// ledger, and the flame a container touches it with. Atmos provides it to <see cref="SubstancesSubSystem.CellAir"/> once
    /// its simulation is up, so substances never reaches into atmos: atmos reads the reagents, not the other way round
    /// (2026-12_matter-model.md). Heat and gas cross through the ledger (Decision 67), never through this.
    /// </summary>
    public interface ICellAir
    {
        /// <summary>The cell under <paramref name="world"/>: its temperature, and its heat capacity in J/K; false where there is none.</summary>
        bool TryGetAir(Vector3 world, out float kelvin, out float heatCapacity);

        /// <summary>The ledger site of the cell under <paramref name="world"/>; false where there is none.</summary>
        bool TryGetSite(Vector3 world, out MatterSite site);

        /// <summary>A flame at <paramref name="kelvin"/> touching the cell: atmos's hotspot path, which sets burnable air alight.</summary>
        void ExposeFlame(Vector3 world, float kelvin);
    }
}
