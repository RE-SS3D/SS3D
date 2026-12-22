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

        public static CircuitStats BuildApcStats(
            float gridSupplyKw,
            IPowerStorage apcCell,
            IReadOnlyList<IPowerConsumer> activeAreaConsumers)
        {
            // One pass: this runs for every area every tick. A grid-only machine (a cell charger) never leans on the cell, so
            // the panel's grid and battery readings count the regular loads alone; the load totals still show it.
            float demandKw = 0f;
            float regularDemandKw = 0f;
            float lightingKw = 0f;
            float equipmentKw = 0f;
            float environmentKw = 0f;
            for (int i = 0; i < activeAreaConsumers.Count; i++)
            {
                IPowerConsumer consumer = activeAreaConsumers[i];
                float neededKw = consumer.PowerNeeded;
                demandKw += neededKw;
                if (consumer is not IGridOnlyConsumer)
                {
                    regularDemandKw += neededKw;
                }

                switch (consumer.Channel)
                {
                    case PowerChannel.Lighting:
                        lightingKw += neededKw;
                        break;
                    case PowerChannel.Equipment:
                        equipmentKw += neededKw;
                        break;
                    case PowerChannel.Environment:
                        environmentKw += neededKw;
                        break;
                }
            }

            bool cellMissing = apcCell == null || apcCell.MaxCapacityKwh <= 0f;
            float batteryCharge = cellMissing ? 0f : apcCell.StoredEnergyKwh / apcCell.MaxCapacityKwh;

            return new CircuitStats
            {
                TotalSupplyKw = gridSupplyKw,
                TotalDemandKw = demandKw,
                ApcBatteryCharge = batteryCharge,
                ApcCellMissing = cellMissing,
                LightingLoadKw = lightingKw,
                EquipmentLoadKw = equipmentKw,
                EnvironmentLoadKw = environmentKw,
                GridMeetsLoad = gridSupplyKw >= regularDemandKw,
                BatteryDraining = gridSupplyKw < regularDemandKw && apcCell is { StoredEnergyKwh: > 0f, IsOn: true },
            };
        }

        public static void PowerAreaConsumers(
            IApcChannelSource apc,
            IPowerStorage apcCell,
            float gridSupplyKw,
            IReadOnlyList<IPowerConsumer> areaConsumers,
            IReadOnlyList<IPowerConsumer> activeAreaConsumers,
            float tickSeconds = ElectricityUnits.DefaultTickSeconds)
        {
            PowerAreaConsumers(
                apc,
                apcCell,
                gridSupplyKw,
                areaConsumers,
                activeAreaConsumers,
                tickSeconds,
                poweredScratch: null,
                poweredSetScratch: null);
        }

        /// <summary>
        /// Hot-path variant. Pass reusable <paramref name="poweredScratch"/> /
        /// <paramref name="poweredSetScratch"/> to avoid per-tick List/HashSet allocs.
        /// </summary>
        /// <remarks>
        /// Regular consumers draw on grid supply plus the APC cell. Grid-only consumers (<see cref="IGridOnlyConsumer"/>) are
        /// funded afterwards from the grid supply the regular ones left, and never cause a cell draw. Grid supply nobody
        /// used goes into the cell.
        /// </remarks>
        public static void PowerAreaConsumers(
            IApcChannelSource apc,
            IPowerStorage apcCell,
            float gridSupplyKw,
            IReadOnlyList<IPowerConsumer> areaConsumers,
            IReadOnlyList<IPowerConsumer> activeAreaConsumers,
            float tickSeconds,
            List<IPowerConsumer> poweredScratch,
            HashSet<IPowerConsumer> poweredSetScratch)
        {
            float cellDeliverableKw = apcCell is { IsOn: true } ? apcCell.MaxDeliverableKw(tickSeconds) : 0f;
            float totalBudgetKw = gridSupplyKw + cellDeliverableKw;

            List<IPowerConsumer> poweredConsumers = poweredScratch ?? new List<IPowerConsumer>();
            bool hasGridOnly = SplitGridOnly(activeAreaConsumers, RegularScratch, GridOnlyScratch);
            IReadOnlyList<IPowerConsumer> regular = hasGridOnly ? RegularScratch : activeAreaConsumers;
            PowerConsumerAllocation.AllocateUnderBudget(regular, totalBudgetKw, poweredConsumers);

            float poweredDemandKw = SumPowerNeeded(poweredConsumers);
            float gridLeftoverKw = gridSupplyKw - poweredDemandKw;
            float cellRefillKw = 0f;

            if (gridLeftoverKw < 0f && apcCell != null)
            {
                apcCell.RemovePowerKw(-gridLeftoverKw, tickSeconds);
            }
            else if (gridLeftoverKw > 0f)
            {
                cellRefillKw = gridLeftoverKw;
                if (hasGridOnly)
                {
                    cellRefillKw -= FundGridOnly(GridOnlyScratch, gridLeftoverKw, tickSeconds, poweredConsumers);
                }
            }

            if (cellRefillKw > 0f && apcCell != null)
            {
                apcCell.AddPowerKw(cellRefillKw, tickSeconds);
            }

            // Assign final status once per consumer. Setting Inactive then Powered every tick
            // flickers SyncVar OnChange (e.g. airlock close timers never fire — fixed thrice).
            HashSet<IPowerConsumer> poweredSet = poweredSetScratch ?? new HashSet<IPowerConsumer>();
            poweredSet.Clear();
            for (int i = 0; i < poweredConsumers.Count; i++)
            {
                poweredSet.Add(poweredConsumers[i]);
            }

            for (int i = 0; i < areaConsumers.Count; i++)
            {
                IPowerConsumer consumer = areaConsumers[i];
                PowerStatus target = poweredSet.Contains(consumer)
                    ? PowerStatus.Powered
                    : PowerStatus.Inactive;
                if (consumer.PowerStatus != target)
                {
                    consumer.PowerStatus = target;
                    PowerStateVersion.Bump();
                }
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
            return 0;
        }
    }
}
