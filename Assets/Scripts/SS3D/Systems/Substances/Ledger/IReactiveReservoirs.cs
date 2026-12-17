using System.Collections.Generic;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// Reservoirs whose sites run the gas recipes on the reactions stage (<see cref="GasReactionStage"/>): pipe networks,
    /// canisters, tanks. Gas cells aren't: they react inside atmos's tick (2026-12_matter-model.md Decision 88).
    /// </summary>
    public interface IReactiveReservoirs : IMatterReservoirs
    {
        /// <summary>Adds the index of every site that can hold gas now.</summary>
        void CopySites(List<int> into);
    }
}
