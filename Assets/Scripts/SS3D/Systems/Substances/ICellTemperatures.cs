using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// The air temperature at a point, for a container to settle toward. Atmos provides it to
    /// <see cref="SubstancesSubSystem.CellTemperatures"/> once its simulation is up, so substances never reach into atmos:
    /// atmos reads the reagents, not the other way round (2026-12_matter-model.md). Phase 2 replaces the settling with heat
    /// exchanged with the cell on the matter tick, through the same seam.
    /// </summary>
    public interface ICellTemperatures
    {
        /// <summary>The temperature of the cell under <paramref name="world"/>; false where there is none.</summary>
        bool TryGetTemperatureAt(Vector3 world, out float kelvin);
    }
}
