using SS3D.Logging;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// Class to store all connected consumers, producers and storages of electric power.
    /// It handles distributing power to all of those.
    /// </summary>
    public class Circuit
    {
        private List<IPowerConsumer> _consumers;
        private List<IPowerProducer> _producers;
        private List<IPowerStorage> _storages;
        private List<IApcChannelSource> _apcChannelSources;
        private Func<IPowerConsumer, bool> _includeInCableDistribution;

        // The consumers this circuit feeds itself: those their room feeds are left out (_includeInCableDistribution).
        private readonly PowerLoad _cableLoad = new();
        private bool _cableLoadStale = true;
        private PowerLoads _loads;

        private readonly List<IPowerConsumer> _activeConsumersScratch = new();
        private readonly List<IPowerConsumer> _poweredConsumersScratch = new();
        private readonly HashSet<IPowerConsumer> _poweredSetScratch = new();
        private readonly List<IPowerStorage> _storageScratch = new();

        private float _pendingProducerSurplus;

        // kW each SMES has put out so far this tick. Cables, rooms and APC cells share one output rating between them, as
        // /tg/'s SMES adds exactly its output level to the powernet.
        private readonly Dictionary<IPowerStorage, float> _outputKw = new();

        // Float slack before a draw counts as more than the SMES units can give.
        private const float OverdrawKw = 0.001f;

        public Circuit()
        {
            _consumers = new();
            _producers = new();
            _storages = new();
            _apcChannelSources = new();
        }

        /// <param name="includeInCableDistribution">Whether this circuit feeds the consumer itself, rather than its room.</param>
        /// <param name="loads">Told which consumers it feeds, so their changed draws reach its sums.</param>
        internal void SetCableDistributionFilter(Func<IPowerConsumer, bool> includeInCableDistribution, PowerLoads loads = null)
        {
            _includeInCableDistribution = includeInCableDistribution;
            _loads = loads;
            _cableLoadStale = true;
        }

        /// <summary>Which consumers their rooms feed has changed: the circuit asks again before it is next used.</summary>
        internal void ResortConsumers() => _cableLoadStale = true;

        /// <summary>
        /// Add an electric device to the circuit. An electric device can be a consumer and a producer, or
        /// a consumer and storage at the same time, or consumer, producer and storage. In this case, the electric device
        /// can end up in multiple lists simultaneously.
        /// </summary>
        public void AddElectricDevice(IElectricDevice device)
        {
            switch (device)
            {
                case IPowerConsumer consumer:
                    _consumers.Add(consumer);
                    _cableLoadStale = true;
                    break;

                case IPowerProducer producer:
                    _producers.Add(producer);
                    break;

                case IPowerStorage storage:
                    _storages.Add(storage);
                    break;
            }

            if (device is IApcChannelSource apcChannelSource)
            {
                _apcChannelSources.Add(apcChannelSource);
            }
        }

        public bool ContainsDevice(IElectricDevice device)
        {
            return device switch
            {
                IPowerConsumer consumer => _consumers.Contains(consumer),
                IPowerProducer producer => _producers.Contains(producer),
                IPowerStorage storage => _storages.Contains(storage),
                _ => _apcChannelSources.Contains(device as IApcChannelSource),
            };
        }

        public IReadOnlyList<IPowerConsumer> GetConsumers() => _consumers;

        /// <summary>Something here takes power: a consumer, an SMES or an APC. A producer alone is on no grid.</summary>
        public bool HasLoadOrStorage => _consumers.Count > 0 || _storages.Count > 0 || _apcChannelSources.Count > 0;

        public IReadOnlyList<IApcChannelSource> ApcChannelSources => _apcChannelSources;

        /// <summary>The SMES units here: what they hold, and what they can put out: nothing when off, empty or with their output turned down to 0. An APC's cell feeds its own room only.</summary>
        public void ReadStorage(float tickSeconds, out float storedKwh, out float capacityKwh, out float outputKw)
        {
            storedKwh = 0f;
            capacityKwh = 0f;
            outputKw = 0f;
            foreach (IPowerStorage storage in _storages)
            {
                if (IsApcCellStorage(storage))
                    continue;

                storedKwh += storage.StoredEnergyKwh;
                capacityKwh += storage.MaxCapacityKwh;
                if (storage.IsOn)
                    outputKw += Math.Max(0f, Math.Min(storage.MaxDeliverableKw(tickSeconds), storage.MaxDischargeRateKw));
            }
        }

        public float GetProducerSupplyKw() => _producers.Sum(producer => producer.PowerProduction);

        public CircuitStats GetStats(IPowerStorage apcCell)
        {
            PowerLoad load = CableLoad();
            ApcControlFlags channels = GetEnabledChannels();
            float supplyKw = GetProducerSupplyKw();
            float demandKw = load.DemandKw(channels);
            float batteryCharge = apcCell != null && apcCell.MaxCapacityKwh > 0f
                ? apcCell.StoredEnergyKwh / apcCell.MaxCapacityKwh
                : 0f;

            return new CircuitStats
            {
                TotalSupplyKw = supplyKw,
                TotalDemandKw = demandKw,
                ApcBatteryCharge = batteryCharge,
                LightingLoadKw = load.DemandKw(channels & ApcControlFlags.Lighting),
                EquipmentLoadKw = load.DemandKw(channels & ApcControlFlags.Equipment),
                EnvironmentLoadKw = load.DemandKw(channels & ApcControlFlags.Environment),
                GridMeetsLoad = supplyKw >= demandKw,
                BatteryDraining = supplyKw < demandKw && apcCell is { StoredEnergyKwh: > 0f, IsOn: true },
            };
        }

        /// <summary>
        /// Do an update on the whole circuit power. Produce power, consume power that needs to be consumed, and charge stuff that can be charged.
        /// </summary>
        public void UpdateCircuitPower(float tickSeconds = ElectricityUnits.DefaultTickSeconds)
        {
            UpdateCableDistributionOnly(tickSeconds);
            ChargePendingProducerSurplus(tickSeconds);
        }

        /// <summary>
        /// Powers cable-distributed consumers and records producer surplus for later SMES charging.
        /// Area-scoped consumers are handled separately via <see cref="DrawGridPowerForArea"/>.
        /// </summary>
        public void UpdateCableDistributionOnly(float tickSeconds = ElectricityUnits.DefaultTickSeconds)
        {
            _outputKw.Clear();
            float supplyKw = 0f;
            for (int i = 0; i < _producers.Count; i++)
            {
                supplyKw += _producers[i].PowerProduction;
            }

            FillAvailableNonApcStorages(_storageScratch, tickSeconds);
            float budgetKw = supplyKw;
            for (int i = 0; i < _storageScratch.Count; i++)
            {
                budgetKw += DeliverableKw(_storageScratch[i], tickSeconds);
            }

            float spentKw = PowerCableLoad(CableLoad(), budgetKw, tickSeconds);
            if (spentKw > supplyKw)
            {
                SortStoragesByDeliverableAscending(_storageScratch, tickSeconds);
                DrainBatteries(spentKw - supplyKw, _storageScratch, tickSeconds);
            }

            _pendingProducerSurplus = Math.Max(0f, supplyKw - spentKw);
        }

        /// <summary>
        /// Powers what this circuit feeds itself. Most circuits are a lone light or machine with no source, and most others
        /// have enough: both only compare sums. Who goes without is worked out machine by machine while a shortage lasts.
        /// </summary>
        /// <returns>kW drawn.</returns>
        private float PowerCableLoad(PowerLoad load, float budgetKw, float tickSeconds)
        {
            if (budgetKw <= 0f)
            {
                load.PowerChannels(ApcControlFlags.None);
                return 0f;
            }

            // No room feeds these consumers, but the APCs on their own circuit still switch their channels.
            ApcControlFlags channels = GetEnabledChannels();
            float demandKw = load.DemandKw(channels);
            if (demandKw <= budgetKw)
            {
                load.PowerChannels(channels);
                load.FundGridOnly(channels, tickSeconds);
                return demandKw;
            }

            AreaApcPowerDistribution.FillActiveConsumers(load.Consumers, channels, _activeConsumersScratch);
            PowerConsumerAllocation.AllocateUnderBudget(_activeConsumersScratch, budgetKw, _poweredConsumersScratch);
            float spentKw = AreaApcPowerDistribution.SumPowerNeeded(_poweredConsumersScratch);
            _poweredSetScratch.Clear();
            for (int i = 0; i < _poweredConsumersScratch.Count; i++)
            {
                _poweredSetScratch.Add(_poweredConsumersScratch[i]);
            }

            load.PowerOnly(_poweredSetScratch);
            FundGridOnlyConsumers(_poweredConsumersScratch, tickSeconds);
            return spentKw;
        }

        // A grid-only machine no APC serves (wired by adjacency) is funded here, or it would draw and gain nothing.
        private static void FundGridOnlyConsumers(List<IPowerConsumer> powered, float tickSeconds)
        {
            for (int i = 0; i < powered.Count; i++)
            {
                if (powered[i] is IGridOnlyConsumer consumer)
                {
                    consumer.ServerOnFunded(consumer.PowerNeeded, tickSeconds);
                }
            }
        }

        private PowerLoad CableLoad()
        {
            if (!_cableLoadStale)
            {
                return _cableLoad;
            }

            _cableLoad.Clear();
            for (int i = 0; i < _consumers.Count; i++)
            {
                IPowerConsumer consumer = _consumers[i];
                if (_includeInCableDistribution == null || _includeInCableDistribution(consumer))
                {
                    _cableLoad.Add(consumer);
                    _loads?.Assign(consumer, _cableLoad);
                }
            }

            _cableLoadStale = false;
            return _cableLoad;
        }

        /// <summary>
        /// Charge non-APC storages from producer surplus left after cable and area distribution.
        /// </summary>
        public void ChargePendingProducerSurplus(float tickSeconds = ElectricityUnits.DefaultTickSeconds)
        {
            if (_pendingProducerSurplus <= 0f)
            {
                _pendingProducerSurplus = 0f;
                return;
            }

            _pendingProducerSurplus = ChargeStorages(_pendingProducerSurplus, tickSeconds);
        }

        /// <summary>
        /// Grid headroom available to an APC on this circuit after cable loads are served this tick.
        /// </summary>
        public float GetAvailableGridSupplyForArea(float tickSeconds = ElectricityUnits.DefaultTickSeconds)
        {
            float storageSupply = 0f;
            for (int i = 0; i < _storages.Count; i++)
            {
                IPowerStorage storage = _storages[i];
                if (IsApcCellStorage(storage) || !storage.IsOn)
                {
                    continue;
                }

                storageSupply += DeliverableKw(storage, tickSeconds);
            }

            return Math.Max(0f, _pendingProducerSurplus + storageSupply);
        }

        public float PendingProducerSurplus => _pendingProducerSurplus;

        /// <summary>
        /// Draw power from producers and non-APC storages on this circuit for area-scoped consumers.
        /// </summary>
        public float DrawGridPowerForArea(float requestedKw, float tickSeconds = ElectricityUnits.DefaultTickSeconds)
        {
            if (requestedKw <= 0f)
            {
                return 0f;
            }

            float remaining = requestedKw;
            float fromSurplus = Math.Min(remaining, _pendingProducerSurplus);
            remaining -= fromSurplus;
            _pendingProducerSurplus -= fromSurplus;

            if (remaining > 0f)
            {
                FillAvailableNonApcStorages(_storageScratch, tickSeconds);
                SortStoragesByDeliverableAscending(_storageScratch, tickSeconds);
                DrainBatteries(remaining, _storageScratch, tickSeconds);
            }

            return requestedKw - remaining;
        }

        /// <summary>
        /// Drain batteries from storages equally.
        /// </summary>
        /// <param name="powerKw">Power to drain in kW. Must be less than or equal to the sum of available discharge rates.</param>
        /// <param name="storages">Storages to drain from</param>
        private void DrainBatteries(float powerKw, List<IPowerStorage> storages, float tickSeconds)
        {
            if (storages.Count == 0 || powerKw <= 0f)
            {
                return;
            }

            float availableKw = 0f;
            for (int i = 0; i < storages.Count; i++)
            {
                availableKw += DeliverableKw(storages[i], tickSeconds);
            }

            if (powerKw > availableKw + OverdrawKw)
            {
                Log.Error(this, "Energy requested for draining batteries is greater than available energy in batteries." +
                    "This will result in creating some free energy.");
            }

            powerKw = Math.Min(powerKw, availableKw);
            float equalAmount = powerKw / storages.Count;
            for (int i = 0; i < storages.Count; i++)
            {
                float deliverable = DeliverableKw(storages[i], tickSeconds);
                if (equalAmount > deliverable)
                {
                    powerKw -= Discharge(storages[i], deliverable, tickSeconds);
                    equalAmount = storages.Count - i - 1 > 0 ? powerKw / (storages.Count - i - 1) : 0f;
                }
                else
                {
                    powerKw -= Discharge(storages[i], equalAmount, tickSeconds);
                }
            }
        }

        /// <summary>
        /// Distribute available power equally to power storages.
        /// </summary>
        /// <param name="availablePowerKw">Producer surplus in kW after consuming.</param>
        /// <returns>Leftover power in kW if storages are full or charge-limited.</returns>
        private float ChargeStorages(float availablePowerKw, float tickSeconds)
        {
            if (availablePowerKw <= 0f)
            {
                return 0f;
            }

            _storageScratch.Clear();
            for (int i = 0; i < _storages.Count; i++)
            {
                IPowerStorage storage = _storages[i];
                if (storage.RemainingCapacityKwh > 0f
                    && storage.IsOn
                    && storage.MaxChargeRateKw > 0f
                    && !IsApcCellStorage(storage))
                {
                    _storageScratch.Add(storage);
                }
            }

            if (_storageScratch.Count == 0)
            {
                return availablePowerKw;
            }

            SortStoragesByRemainingCapacityAscending(_storageScratch);

            float equalAmount = availablePowerKw / _storageScratch.Count;
            for (int i = 0; i < _storageScratch.Count; i++)
            {
                float maxChargeKw = _storageScratch[i].MaxChargeRateKw;
                float chargeKw = Math.Min(equalAmount, maxChargeKw);
                float absorbed = _storageScratch[i].AddPowerKw(chargeKw, tickSeconds);
                availablePowerKw -= absorbed;
                equalAmount = _storageScratch.Count - i - 1 > 0 ? availablePowerKw / (_storageScratch.Count - i - 1) : 0f;
            }

            return availablePowerKw;
        }

        private ApcControlFlags GetEnabledChannels()
        {
            if (_apcChannelSources.Count == 0)
            {
                return ApcControlFlags.All;
            }

            ApcControlFlags enabled = ApcControlFlags.None;
            foreach (IApcChannelSource apc in _apcChannelSources)
            {
                enabled |= apc.Channels;
            }

            return enabled;
        }

        private void FillAvailableNonApcStorages(List<IPowerStorage> results, float tickSeconds)
        {
            results.Clear();
            for (int i = 0; i < _storages.Count; i++)
            {
                IPowerStorage storage = _storages[i];
                if (IsApcCellStorage(storage) || !storage.IsOn)
                {
                    continue;
                }

                if (DeliverableKw(storage, tickSeconds) > 0f)
                {
                    results.Add(storage);
                }
            }
        }

        /// <summary>What an SMES can still put out this tick.</summary>
        private float DeliverableKw(IPowerStorage storage, float tickSeconds)
        {
            _outputKw.TryGetValue(storage, out float usedKw);
            return Math.Max(0f, Math.Min(storage.MaxDeliverableKw(tickSeconds), storage.MaxDischargeRateKw - usedKw));
        }

        private float Discharge(IPowerStorage storage, float kw, float tickSeconds)
        {
            float removedKw = storage.RemovePowerKw(kw, tickSeconds);
            _outputKw.TryGetValue(storage, out float usedKw);
            _outputKw[storage] = usedKw + removedKw;
            return removedKw;
        }

        private void SortStoragesByDeliverableAscending(List<IPowerStorage> storages, float tickSeconds)
        {
            // Insertion sort — storage lists are tiny; avoids Comparison<> alloc from List.Sort lambda.
            for (int i = 1; i < storages.Count; i++)
            {
                IPowerStorage current = storages[i];
                float currentDeliverable = DeliverableKw(current, tickSeconds);
                int j = i - 1;
                while (j >= 0 && DeliverableKw(storages[j], tickSeconds) > currentDeliverable)
                {
                    storages[j + 1] = storages[j];
                    j--;
                }

                storages[j + 1] = current;
            }
        }

        private static void SortStoragesByRemainingCapacityAscending(List<IPowerStorage> storages)
        {
            for (int i = 1; i < storages.Count; i++)
            {
                IPowerStorage current = storages[i];
                float currentCapacity = current.RemainingCapacityKwh;
                int j = i - 1;
                while (j >= 0 && storages[j].RemainingCapacityKwh > currentCapacity)
                {
                    storages[j + 1] = storages[j];
                    j--;
                }

                storages[j + 1] = current;
            }
        }

        private static bool IsApcCellStorage(IPowerStorage storage) => storage is IApcChannelSource;
    }
}
