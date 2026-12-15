using SS3D.Core;
using SS3D.Systems.Substances;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// Atmos as the air containers read and touch with flame (<see cref="AtmosCellAir"/>), and its cells as the exchange
    /// ledger's <see cref="MatterSiteKind.Cell"/> reservoirs (<see cref="AtmosLedgerSite"/>, 2026-12_matter-model.md).
    /// </summary>
    public sealed partial class AtmosSubSystem
    {
        private AtmosCellAir _cellAir;

        /// <summary>Server: the ledger, once substances is up; null before.</summary>
        public static MatterLedger Ledger => SubSystems.TryGet(out SubstancesSubSystem substances) ? substances.Ledger : null;

        /// <summary>The cells as ledger reservoirs; null until the simulation is up.</summary>
        public AtmosLedgerSite LedgerSite => _cellAir?.Site;

        /// <summary>Hands substances the simulation's air and the ledger its cells once it is up (null takes both back).</summary>
        private void BindCellAir(AtmosCellAir air)
        {
            if (SubSystems.TryGet(out SubstancesSubSystem substances))
            {
                if (air != null || ReferenceEquals(substances.CellAir, _cellAir))
                    substances.CellAir = air;
                if (air != null)
                {
                    air.Site.Ledger = substances.Ledger;
                    substances.Ledger?.Bind(MatterSiteKind.Cell, air.Site);
                }
                else if (_cellAir != null)
                    substances.Ledger?.Unbind(_cellAir.Site);
            }

            _cellAir = air;
        }
    }
}
