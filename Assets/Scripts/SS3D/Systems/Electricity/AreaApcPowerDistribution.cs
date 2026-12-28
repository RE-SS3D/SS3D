using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Area;
using System;
using System.Collections.Generic;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// Powers consumers from their area APC without requiring a cable path to each device.
    /// Grid supply comes from the APC's cable circuit; the APC cell covers local deficits.
    /// </summary>
    public static class AreaApcPowerDistribution
    {
        // Server main thread only. Reused so an area with a grid-only machine allocates nothing per tick.
        // The grid left for grid-only machines is a difference of float sums, which can land a hair under a share that
        // exactly fits: without this slack a 10 W idle charger reads unpowered.
        private const float GridRoundingKw = 0.0001f;

        [RoundScoped]
        private static readonly List<IPowerConsumer> RegularScratch = new();

        [RoundScoped]
        private static readonly List<IPowerConsumer> GridOnlyScratch = new();

        [RoundScoped]
        private static readonly List<IPowerConsumer> FundedScratch = new();

        [RoundScoped]
        private static readonly List<IPowerConsumer> ActiveScratch = new();

        [RoundScoped]
        private static readonly List<IPowerConsumer> PoweredScratch = new();

        [RoundScoped]
        private static readonly HashSet<IPowerConsumer> PoweredSetScratch = new();

        public static bool IsAreaScopedConsumer(IPowerConsumer consumer)
        {
            if (SubSystems.TryGet(out ElectricitySubSystem electricity))
            {
                return electricity.IsIndexedAreaScopedConsumer(consumer);
            }

            return consumer is IElectricDevice device
                && SubSystems.TryGet(out AreaSubSystem areaSubSystem)
                && areaSubSystem.TryGetEffectiveApcForDevice(device, out _);
        }

        public static List<IPowerConsumer> GetConsumersForApc(
            IApcChannelSource apc,
            IReadOnlyList<IPowerConsumer> registeredConsumers)
        {
            var scoped = new List<IPowerConsumer>();
            if (!SubSystems.TryGet(out AreaSubSystem areaSubSystem))
            {
                return scoped;
            }

            foreach (IPowerConsumer consumer in registeredConsumers)
            {
                if (consumer is IElectricDevice device
                    && areaSubSystem.TryGetEffectiveApcForDevice(device, out IApcChannelSource effectiveApc)
                    && ReferenceEquals(effectiveApc, apc))
                {
                    scoped.Add(consumer);
                }
            }

            return scoped;
        }

        public static List<IPowerConsumer> GetActiveConsumers(
            IReadOnlyList<IPowerConsumer> consumers,
            ApcControlFlags enabledChannels)
        {
            var activeConsumers = new List<IPowerConsumer>();
            FillActiveConsumers(consumers, enabledChannels, activeConsumers);
            return activeConsumers;
        }

        /// <summary>
        /// Hot-path variant: clears and fills <paramref name="results"/> with no new List.
        /// Takes <see cref="IReadOnlyList{T}"/> and indexes — foreach over <see cref="IEnumerable{T}"/>
        /// boxes List's enumerator (~40 B per APC per tick).
        /// </summary>
        public static void FillActiveConsumers(
            IReadOnlyList<IPowerConsumer> consumers,
            ApcControlFlags enabledChannels,
            List<IPowerConsumer> results)
        {
            results.Clear();
            if (consumers == null)
            {
                return;
            }

            for (int i = 0; i < consumers.Count; i++)
            {
                IPowerConsumer consumer = consumers[i];
                if (IsChannelEnabled(consumer.Channel, enabledChannels))
                {
                    results.Add(consumer);
                }
            }
        }

        public static bool IsChannelEnabled(PowerChannel channel, ApcControlFlags enabledChannels) =>
            PowerGate.IsChannelEnabled(channel, enabledChannels);

        /// <summary>The panel's reading of a room: what its channels in <paramref name="channels"/> draw, and what feeds them.</summary>
        public static CircuitStats BuildApcStats(float gridSupplyKw, IPowerStorage apcCell, PowerLoad load, ApcControlFlags channels)
        {
            // A grid-only machine (a cell charger) never leans on the cell, so the panel's grid and battery readings count the
            // regular loads alone; the load totals still show it.
            float regularDemandKw = load.RegularDemandKw(channels);

            bool cellMissing = apcCell == null || apcCell.MaxCapacityKwh <= 0f;
            float batteryCharge = cellMissing ? 0f : apcCell.StoredEnergyKwh / apcCell.MaxCapacityKwh;

            return new CircuitStats
            {
                TotalSupplyKw = gridSupplyKw,
                TotalDemandKw = load.DemandKw(channels),
                ApcBatteryCharge = batteryCharge,
                ApcCellMissing = cellMissing,
                LightingLoadKw = load.DemandKw(channels & ApcControlFlags.Lighting),
                EquipmentLoadKw = load.DemandKw(channels & ApcControlFlags.Equipment),
                EnvironmentLoadKw = load.DemandKw(channels & ApcControlFlags.Environment),
                GridMeetsLoad = gridSupplyKw >= regularDemandKw,
                BatteryDraining = gridSupplyKw < regularDemandKw && apcCell is { StoredEnergyKwh: > 0f, IsOn: true },
            };
        }

        /// <summary>
        /// One tick of a room's power. Regular consumers draw on grid supply plus the APC cell. Grid-only consumers
        /// (<see cref="IGridOnlyConsumer"/>) are funded afterwards from the grid supply the regular ones left, and never cause a
        /// cell draw. Grid supply nobody used goes into the cell.
        /// </summary>
        /// <remarks>
        /// Almost always there is enough for everything, and then this only compares sums. Who goes without is worked out
        /// machine by machine, each tick a shortage lasts.
        /// </remarks>
        public static void PowerRoom(
            IPowerStorage apcCell,
            float gridSupplyKw,
            PowerLoad load,
            ApcControlFlags channels,
            float tickSeconds = ElectricityUnits.DefaultTickSeconds)
        {
            float budgetKw = gridSupplyKw + (apcCell is { IsOn: true } ? apcCell.MaxDeliverableKw(tickSeconds) : 0f);
            if (budgetKw <= 0f || channels == ApcControlFlags.None)
            {
                load.PowerChannels(ApcControlFlags.None);
                SettleCell(apcCell, gridSupplyKw, tickSeconds);
                return;
            }

            float regularKw = load.RegularDemandKw(channels);
            float demandKw = load.DemandKw(channels);
            bool hasGridOnly = demandKw > regularKw;
            if (regularKw <= budgetKw && hasGridOnly && gridSupplyKw <= regularKw)
            {
                // A charger in a room with no grid power to spare: as steady a state as having enough.
                load.PowerChannels(channels, gridOnly: false);
                SettleCell(apcCell, gridSupplyKw - regularKw, tickSeconds);
                return;
            }

            if (regularKw > budgetKw || (hasGridOnly && demandKw > gridSupplyKw))
            {
                PowerInShortage(apcCell, gridSupplyKw, budgetKw, load, channels, tickSeconds);
                return;
            }

            load.PowerChannels(channels);
            load.FundGridOnly(channels, tickSeconds);
            SettleCell(apcCell, gridSupplyKw - demandKw, tickSeconds);
        }

        private static void PowerInShortage(
            IPowerStorage apcCell,
            float gridSupplyKw,
            float budgetKw,
            PowerLoad load,
            ApcControlFlags channels,
            float tickSeconds)
        {
            FillActiveConsumers(load.Consumers, channels, ActiveScratch);
            bool hasGridOnly = SplitGridOnly(ActiveScratch, RegularScratch, GridOnlyScratch);
            PowerConsumerAllocation.AllocateUnderBudget(hasGridOnly ? RegularScratch : ActiveScratch, budgetKw, PoweredScratch);

            float gridLeftoverKw = gridSupplyKw - SumPowerNeeded(PoweredScratch);
            if (hasGridOnly && gridLeftoverKw > 0f)
            {
                gridLeftoverKw = Math.Max(0f, gridLeftoverKw - FundGridOnly(GridOnlyScratch, gridLeftoverKw, tickSeconds, PoweredScratch));
            }

            SettleCell(apcCell, gridLeftoverKw, tickSeconds);
            PoweredSetScratch.Clear();
            for (int i = 0; i < PoweredScratch.Count; i++)
            {
                PoweredSetScratch.Add(PoweredScratch[i]);
            }

            load.PowerOnly(PoweredSetScratch);
        }

        /// <summary>The cell takes the grid supply nobody used, or pays what the grid fell short (below zero).</summary>
        private static void SettleCell(IPowerStorage apcCell, float gridLeftoverKw, float tickSeconds)
        {
            if (apcCell == null)
            {
                return;
            }

            if (gridLeftoverKw < 0f)
            {
                apcCell.RemovePowerKw(-gridLeftoverKw, tickSeconds);
            }
            else if (gridLeftoverKw > 0f)
            {
                apcCell.AddPowerKw(gridLeftoverKw, tickSeconds);
            }
        }

        /// <summary>Splits the active consumers; false (and the lists untouched) when none is grid-only, the common case.</summary>
        private static bool SplitGridOnly(
            IReadOnlyList<IPowerConsumer> active,
            List<IPowerConsumer> regular,
            List<IPowerConsumer> gridOnly)
        {
            bool any = false;
            for (int i = 0; i < active.Count && !any; i++)
            {
                any = active[i] is IGridOnlyConsumer;
            }

            if (!any)
            {
                return false;
            }

            regular.Clear();
            gridOnly.Clear();
            for (int i = 0; i < active.Count; i++)
            {
                (active[i] is IGridOnlyConsumer ? gridOnly : regular).Add(active[i]);
            }

            return true;
        }

        /// <summary>Funds the grid-only consumers from the grid left over, calls each one, and returns the kW it spent.</summary>
        private static float FundGridOnly(
            List<IPowerConsumer> gridOnly,
            float budgetKw,
            float tickSeconds,
            List<IPowerConsumer> poweredConsumers)
        {
            PowerConsumerAllocation.AllocateUnderBudget(gridOnly, budgetKw + GridRoundingKw, FundedScratch);
            float spentKw = 0f;
            for (int i = 0; i < FundedScratch.Count; i++)
            {
                IPowerConsumer consumer = FundedScratch[i];
                spentKw += consumer.PowerNeeded;
                poweredConsumers.Add(consumer);
                ((IGridOnlyConsumer)consumer).ServerOnFunded(consumer.PowerNeeded, tickSeconds);
            }

            return spentKw;
        }

        /// <summary>
        /// Refills an APC's cell from what its circuit can spare, generator surplus first and then SMES output, as far as
        /// <paramref name="upToCharge"/> of the cell and at most <paramref name="maxKw"/>.
        /// </summary>
        /// <returns>kW the cell absorbed.</returns>
        public static float RefillCell(
            IPowerStorage cell,
            Circuit circuit,
            float tickSeconds,
            float upToCharge = 1f,
            float maxKw = float.PositiveInfinity)
        {
            if (cell == null || circuit == null)
            {
                return 0f;
            }

            float roomKwh = (cell.MaxCapacityKwh * upToCharge) - cell.StoredEnergyKwh;
            if (roomKwh <= 0f)
            {
                return 0f;
            }

            float requestKw = Math.Min(
                Math.Min(maxKw, ElectricityUnits.KwhToKw(roomKwh, tickSeconds)),
                circuit.GetAvailableGridSupplyForArea(tickSeconds));
            if (requestKw <= 0f)
            {
                return 0f;
            }

            float absorbedKw = cell.AddPowerKw(requestKw, tickSeconds);
            if (absorbedKw > 0f)
            {
                circuit.DrawGridPowerForArea(absorbedKw, tickSeconds);
            }

            return absorbedKw;
        }

        public static float SumPowerNeeded(IReadOnlyList<IPowerConsumer> consumers)
        {
            float sum = 0f;
            for (int i = 0; i < consumers.Count; i++)
            {
                sum += consumers[i].PowerNeeded;
            }

            return sum;
        }

        /// <summary>Scratch of the last query, so what it holds is no leak: dropped here, or it keeps a round's objects alive.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            RegularScratch.Clear();
            GridOnlyScratch.Clear();
            FundedScratch.Clear();
            ActiveScratch.Clear();
            PoweredScratch.Clear();
            PoweredSetScratch.Clear();
            return 0;
        }
    }
}
