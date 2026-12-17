using SS3D.Systems.Substances;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>A gas holder standing in a tile (a canister, a handheld tank) trading heat with its air through the ledger.</summary>
    public static class AtmosHolderHeat
    {
        /// <summary>
        /// Closes <paramref name="ratePerSecond"/> of the gap to the air a second, solved for both, so a full holder in a small
        /// room stops where they meet. Nothing moves where either holds no gas.
        /// </summary>
        public static void Trade(AtmosLedgerSite cells, MatterSite holder, TileCoord coord, float ratePerSecond, float seconds)
        {
            MatterLedger ledger = cells?.Ledger;
            if (ledger == null || holder.IsNone || !cells.TryGetSite(coord, out MatterSite cell)
                || !ledger.TryGetHeat(holder, out float kelvin, out float capacity)
                || !ledger.TryGetHeat(cell, out float airKelvin, out float airCapacity))
            {
                return;
            }

            float joules = ContainerHeat.ExchangeJoules(kelvin, capacity, airKelvin, airCapacity, ratePerSecond * capacity, seconds);
            if (joules > 0f)
                ledger.HeatNow(holder, cell, joules);
            else if (joules < 0f)
                ledger.HeatNow(cell, holder, -joules);
        }
    }
}
