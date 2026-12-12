using SS3D.Systems.Area;
using System.Collections.Generic;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// The second pass of an area-power tick: an APC's cell refills from the circuit's producer surplus, first come first
    /// served in area order, up to the cell's own charge rate and headroom. It runs after every load is served, so the room's
    /// cell never takes power a later room needed; never from SMES output, so an outage's stored power serves loads; and
    /// before <see cref="Circuit.ChargePendingProducerSurplus"/>, so the room's cell comes before the SMES (electricity.md §4).
    /// Lives apart from <see cref="ElectricitySubSystem"/>, which is at the class-size cap.
    /// </summary>
    internal static class ApcCellRefill
    {
        public static void Run(ElectricitySubSystem electricity, IReadOnlyList<AreaRecord> areas, float tickSeconds)
        {
            for (int i = 0; i < areas.Count; i++)
            {
                if (areas[i].Apc is not IPowerStorage cell
                    || areas[i].Apc is not IElectricDevice apcDevice
                    || !ElectricitySubSystem.TryGetLiveTileObject(apcDevice, out _))
                {
                    continue;
                }

                AreaApcPowerDistribution.RefillCellFromSurplus(cell, electricity.TryGetCircuitForDevice(apcDevice), tickSeconds);
            }
        }
    }
}
