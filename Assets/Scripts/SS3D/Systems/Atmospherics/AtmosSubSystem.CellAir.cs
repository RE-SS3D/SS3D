using SS3D.Core;
using SS3D.Systems.Substances;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>Atmos as the air containers trade heat, gas and flame with (<see cref="AtmosCellAir"/>).</summary>
    public sealed partial class AtmosSubSystem
    {
        private AtmosCellAir _cellAir;

        /// <summary>Hands substances the simulation's air once it is up, and takes it back (and drops it) when it goes.</summary>
        private void BindCellAir(bool bind)
        {
            if (SubSystems.TryGet(out SubstancesSubSystem substances) && (bind || ReferenceEquals(substances.CellAir, _cellAir)))
                substances.CellAir = bind ? _cellAir : null;
            _cellAir = bind ? _cellAir : null;
        }

        /// <summary>The matter tick's exchange stage for containers (Decision 9): after atmos has moved its heat.</summary>
        private void TickContainerHeat()
        {
            if (_cellAir != null && SubSystems.TryGet(out SubstancesSubSystem substances))
                substances.TickContainerHeat(AtmosConstants.TickInterval);
        }
    }
}
