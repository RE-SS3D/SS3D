using SS3D.Core;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>Atmos as the air temperature containers settle toward (<see cref="ICellTemperatures"/>).</summary>
    public sealed partial class AtmosSubSystem : ICellTemperatures
    {
        public bool TryGetTemperatureAt(Vector3 world, out float kelvin)
        {
            kelvin = 0f;
            if (!SubSystems.TryGet(out TileSubSystem tile) || tile.CurrentMap == null)
                return false;

            TileCoord coord = tile.QueryService.WorldToTile(world, tile.CurrentMap.MapId);
            if (!TryGetCellDebugInfo(coord, out AtmosCellDebugInfo info))
                return false;

            kelvin = info.Temperature;
            return true;
        }

        /// <summary>Hands substances this as its air temperature, once the simulation is up.</summary>
        private void BindCellTemperatures()
        {
            if (SubSystems.TryGet(out SubstancesSubSystem substances))
                substances.CellTemperatures = this;
        }

        private void UnbindCellTemperatures()
        {
            if (SubSystems.TryGet(out SubstancesSubSystem substances) && ReferenceEquals(substances.CellTemperatures, this))
                substances.CellTemperatures = null;
        }
    }
}
