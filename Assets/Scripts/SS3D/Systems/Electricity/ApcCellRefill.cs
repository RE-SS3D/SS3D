#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Systems.Area;
using System.Collections.Generic;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// Server: APC cells refill after every area's loads are served, from generator surplus and then SMES output, as
    /// /tg/'s do from the powernet. In /tg/'s stages (<c>charge_channel</c>): every cell gets enough for its air, then its
    /// lights, then its equipment, before any of them fills up. Runs before <see cref="Circuit.ChargePendingProducerSurplus"/>,
    /// so the room's cell comes before the SMES (electricity.md §4).
    /// </summary>
    internal static class ApcCellRefill
    {
        // A little past each threshold, so the channel that comes back stays on.
        private static readonly float[] Stages =
        {
            ApcLoadShedding.Margin,
            ApcLoadShedding.LightingBelow + ApcLoadShedding.Margin,
            ApcLoadShedding.EquipmentBelow + ApcLoadShedding.Margin,
            1f,
        };

        // kW each area's cell has taken this tick, so the stages together stay within its charge rate. Server main thread only.
        private static readonly List<float> TakenKw = new();

        public static void Run(ElectricitySubSystem electricity, IReadOnlyList<AreaRecord> areas, float tickSeconds)
        {
            TakenKw.Clear();
            for (int i = 0; i < areas.Count; i++)
            {
                TakenKw.Add(0f);
            }

            for (int stage = 0; stage < Stages.Length; stage++)
            {
                for (int i = 0; i < areas.Count; i++)
                {
                    if (areas[i].Apc is not IPowerStorage cell
                        || areas[i].Apc is not IElectricDevice apcDevice
                        || !ElectricitySubSystem.TryGetLiveTileObject(apcDevice, out _))
                    {
                        continue;
                    }

                    TakenKw[i] += AreaApcPowerDistribution.RefillCell(
                        cell,
                        electricity.TryGetCircuitForDevice(apcDevice),
                        tickSeconds,
                        Stages[stage],
                        cell.MaxChargeRateKw - TakenKw[i]);
                }
            }
        }
    }
}
