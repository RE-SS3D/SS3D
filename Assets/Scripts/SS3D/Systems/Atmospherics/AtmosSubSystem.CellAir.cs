using SS3D.Core;
using SS3D.Systems.Substances;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>Atmos as the air containers read (<see cref="AtmosCellAir"/>) and its cells as the ledger's (<see cref="AtmosLedgerSite"/>).</summary>
    public sealed partial class AtmosSubSystem
    {
        private AtmosCellAir _cellAir;

        /// <summary>The cells as ledger reservoirs; null until the simulation is up.</summary>
        public AtmosLedgerSite LedgerSite => _cellAir?.Site;

        private void BindCellAir(AtmosCellAir air)
        {
            if (SubSystems.TryGet(out SubstancesSubSystem substances))
                substances.BindAir(air, air?.Site, _cellAir);
            _cellAir = air;
        }
    }
}
