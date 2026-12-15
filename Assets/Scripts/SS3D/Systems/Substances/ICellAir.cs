using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// The air around a container, as substances sees it: its temperature and heat capacity, and the heat, gas and flame a
    /// container puts into it. Atmos provides it to <see cref="SubstancesSubSystem.CellAir"/> once its simulation is up, so
    /// substances never reaches into atmos: atmos reads the reagents, not the other way round (2026-12_matter-model.md).
    /// Heat crosses in real joules; atmos converts to its own tuned scale (Decision 31). Phase 5's exchange ledger replaces
    /// these direct calls with requests and deposits.
    /// </summary>
    public interface ICellAir
    {
        /// <summary>The cell under <paramref name="world"/>: its temperature, and its heat capacity in J/K; false where there is none.</summary>
        bool TryGetAir(Vector3 world, out float kelvin, out float heatCapacity);

        /// <summary>Puts <paramref name="joules"/> of heat into the cell's air (negative takes it out); false where it can't hold heat.</summary>
        bool TryAddHeat(Vector3 world, float joules);

        /// <summary>Releases <paramref name="moles"/> of a reagent with a gas form into the cell at <paramref name="kelvin"/>.</summary>
        bool TryAddGas(Vector3 world, ushort reagent, float moles, float kelvin);

        /// <summary>A flame at <paramref name="kelvin"/> touching the cell: atmos's hotspot path, which sets burnable air alight.</summary>
        void ExposeFlame(Vector3 world, float kelvin);
    }
}
