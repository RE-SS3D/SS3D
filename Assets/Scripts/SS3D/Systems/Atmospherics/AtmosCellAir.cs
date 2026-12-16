using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// A cell's air as a container sees it (<see cref="ICellAir"/>), by tile: its temperature and heat capacity in joules
    /// (2026-12_matter-model.md, Decision 62), its ledger site and a flame. Heat and gas reach it through the ledger
    /// (<see cref="AtmosLedgerSite"/>, Decision 67).
    /// </summary>
    public sealed class AtmosCellAir : ICellAir
    {
        private readonly AtmosLedgerSite _site;
        private readonly ITileQueryService _query;

        /// <param name="query">Finds the tile under a world position; null where only tile coordinates are used (tests).</param>
        public AtmosCellAir(AtmosLedgerSite site, ITileQueryService query)
        {
            _site = site;
            _query = query;
        }

        public AtmosSimulation Simulation => _site?.Simulation;

        /// <summary>The cells as ledger reservoirs.</summary>
        public AtmosLedgerSite Site => _site;

        public bool TryGetAir(Vector3 world, out float kelvin, out float heatCapacity)
        {
            kelvin = 0f;
            heatCapacity = 0f;
            return TryGetTile(world, out TileCoord coord) && TryGetAir(coord, out kelvin, out heatCapacity);
        }

        public bool TryGetSite(Vector3 world, out MatterSite site)
        {
            site = default;
            return TryGetTile(world, out TileCoord coord) && _site.TryGetSite(coord, out site);
        }

        public void ExposeFlame(Vector3 world, float kelvin)
        {
            if (TryGetTile(world, out TileCoord coord))
                ExposeFlame(coord, kelvin);
        }

        /// <summary>A cell's temperature and its heat capacity in J/K; false where there is no cell or no gas in it.</summary>
        public bool TryGetAir(TileCoord coord, out float kelvin, out float heatCapacity)
        {
            kelvin = 0f;
            heatCapacity = 0f;
            return _site != null && _site.TryGetSite(coord, out MatterSite site) && _site.TryGetHeat(site.Index, out kelvin, out heatCapacity);
        }

        /// <summary>A flame touching the cell: <see cref="AtmosIgnition"/>'s hotspot path.</summary>
        public bool ExposeFlame(TileCoord coord, float kelvin) => AtmosIgnition.TryExpose(_site, coord, kelvin);

        private bool TryGetTile(Vector3 world, out TileCoord coord)
        {
            coord = default;
            if (_query == null || Simulation == null)
                return false;

            coord = _query.WorldToTile(world, Simulation.MapId);
            return true;
        }
    }
}
