#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Attributes;
using SS3D.Core;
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

        // The cells with room left this tick. Server main thread only.
        [RoundScoped]
        private static readonly List<Refill> Refills = new();

        public static void Run(ElectricitySubSystem electricity, IReadOnlyList<AreaRecord> areas, float tickSeconds)
        {
            Refills.Clear();
            for (int i = 0; i < areas.Count; i++)
            {
                if (areas[i].Apc is IPowerStorage cell
                    && areas[i].Apc is IElectricDevice apcDevice
                    && ElectricitySubSystem.TryGetLiveTileObject(apcDevice, out _)
                    && cell.StoredEnergyKwh < cell.MaxCapacityKwh
                    && electricity.TryGetCircuitForDevice(apcDevice) is { } circuit)
                {
                    Refills.Add(new Refill { Cell = cell, Circuit = circuit });
                }
            }

            for (int stage = 0; stage < Stages.Length; stage++)
            {
                for (int i = 0; i < Refills.Count; i++)
                {
                    Refill refill = Refills[i];
                    refill.TakenKw += AreaApcPowerDistribution.RefillCell(
                        refill.Cell,
                        refill.Circuit,
                        tickSeconds,
                        Stages[stage],
                        refill.Cell.MaxChargeRateKw - refill.TakenKw);
                    Refills[i] = refill;
                }
            }

            // They hold the round's APCs and circuits, which must not outlive it.
            Refills.Clear();
        }

        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            int held = Refills.Count;
            Refills.Clear();
            return held;
        }

        private struct Refill
        {
            public IPowerStorage Cell;
            public Circuit Circuit;

            // kW taken this tick, so the stages together stay within the cell's charge rate.
            public float TakenKw;
        }
    }
}
