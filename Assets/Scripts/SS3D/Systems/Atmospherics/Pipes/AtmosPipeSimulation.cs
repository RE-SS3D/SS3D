using SS3D.Systems.Tile;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// Server-side gas pipe network bulk simulation and turf interface transfers.
    /// </summary>
    public sealed class AtmosPipeSimulation
    {
        private readonly GasPipeNetworkRegistry _registry;
        private readonly AtmosSimulation _turf;
        private readonly float[] _specificHeats;
        private readonly int _gasTypeCount;
        private readonly AtmosPipeObserver _observer;

        public GasPipeNetworkRegistry Registry => _registry;

        /// <summary>Bit n is set when gas id n is toxic, for a scrubber's Toxins setting.</summary>
        public ulong ToxicGases { get; }

        /// <summary>Specific heat per gas id (J/(mol·K)).</summary>
        public float[] SpecificHeats => _specificHeats;

        /// <summary>How many gas slots a network holds.</summary>
        public int GasTypeCount => _gasTypeCount;

        public AtmosPipeSimulation(
            GasPipeNetworkRegistry registry,
            AtmosSimulation turf,
            float[] specificHeats,
            int gasTypeCount,
            AtmosPipeObserver observer,
            ulong? toxicGases = null)
        {
            _registry = registry;
            _turf = turf;
            _specificHeats = specificHeats;
            _gasTypeCount = gasTypeCount;
            _observer = observer;
            ToxicGases = toxicGases ?? 1UL << AtmosConstants.Plasma.Value;
        }

        /// <summary>
        /// Rebuilds the networks around pipes removed since the last tick, without moving gas: the map editor calls it
        /// while the simulation is paused, so its views see an edit at once.
        /// </summary>
        public void FlushTopology() => _observer?.FlushPendingRebuilds();

        public void Tick(float deltaTime)
        {
            _observer?.FlushPendingRebuilds(force: false);
            ReleaseRemovedSegmentGas();
            ExchangeHeat(deltaTime);
        }

        public bool TryTransferMoles(
            GasPipeNetworkId networkId,
            GasId gasId,
            float requestedMoles,
            TileCoord turfCell,
            PipeTransferDirection direction,
            out float actuallyMoved)
        {
            actuallyMoved = 0f;
            if (requestedMoles <= 0f
                || networkId.IsNone
                || gasId.Value >= _gasTypeCount
                || !_registry.TryGetNetwork(networkId, out GasPipeNetworkRecord network))
            {
                return false;
            }

            if (!_turf.TryGetCellIndex(turfCell, out int cellIndex))
                return false;

            switch (direction)
            {
                case PipeTransferDirection.ToNetwork:
                    return TransferTurfToNetwork(network, gasId, requestedMoles, turfCell, cellIndex, out actuallyMoved);
                case PipeTransferDirection.ToTurf:
                    return TransferNetworkToTurf(network, gasId, requestedMoles, turfCell, cellIndex, out actuallyMoved);
                default:
                    return false;
            }
        }

        public float GetTotalMolesAcrossNetworks()
        {
            float total = 0f;
            foreach (GasPipeNetworkRecord record in _registry.NetworkRecords)
                total += record.GetTotalMoles(_gasTypeCount);

            return total;
        }

        private bool TransferTurfToNetwork(
            GasPipeNetworkRecord network,
            GasId gasId,
            float requestedMoles,
            TileCoord turfCell,
            int cellIndex,
            out float actuallyMoved)
        {
            actuallyMoved = 0f;
            if (!_turf.TryRemoveMoles(turfCell, gasId, requestedMoles, out float removed, out float sourceTemperature))
                return false;

            actuallyMoved = removed;
            if (actuallyMoved <= 0f)
                return false;

            float specificHeat = GetSpecificHeat(gasId);
            float currentCapacity = network.GetHeatCapacity(_specificHeats, _gasTypeCount);
            network.Moles[gasId.Value] += actuallyMoved;
            network.Temperature = AtmosPipeThermo.BlendTemperature(
                network.Temperature,
                currentCapacity,
                actuallyMoved,
                specificHeat,
                sourceTemperature);

            _turf.ActivateRegion(turfCell, 1);
            return true;
        }

        private bool TransferNetworkToTurf(
            GasPipeNetworkRecord network,
            GasId gasId,
            float requestedMoles,
            TileCoord turfCell,
            int cellIndex,
            out float actuallyMoved)
        {
            actuallyMoved = 0f;
            float available = network.Moles[gasId.Value];
            if (available <= 0f)
                return false;

            actuallyMoved = Mathf.Min(requestedMoles, available);
            if (actuallyMoved <= 0f)
                return false;

            float specificHeat = GetSpecificHeat(gasId);
            float sourceTemperature = network.Temperature;
            network.Moles[gasId.Value] -= actuallyMoved;

            if (network.GetTotalMoles(_gasTypeCount) <= 0f)
                network.Temperature = AtmosConstants.StandardTemperature;

            if (!_turf.TryAddMolesAtTemperature(turfCell, gasId, actuallyMoved, sourceTemperature))
            {
                network.Moles[gasId.Value] += actuallyMoved;
                return false;
            }

            _turf.ActivateRegion(turfCell, 1);
            return true;
        }

        private void ReleaseRemovedSegmentGas()
        {
            IReadOnlyList<PipeGasRelease> releases = _registry.PendingReleases;
            for (int i = 0; i < releases.Count; i++)
            {
                PipeGasRelease release = releases[i];
                for (int gasId = 0; gasId < _gasTypeCount; gasId++)
                    _turf.TryAddMolesAtTemperature(release.Coord, new GasId((ushort)gasId), release.Moles[gasId], release.Temperature);

                _turf.ActivateRegion(release.Coord, 1);
            }

            _registry.ClearPendingReleases();
        }

        /// <summary>
        /// Pipes are insulated, as on /tg/: a network keeps its own temperature, and only its
        /// heat-exchange segments trade heat with the room or space around them (atmospherics.md §6).
        /// </summary>
        private void ExchangeHeat(float deltaTime)
        {
            foreach (GasPipeNetworkRecord record in _registry.NetworkRecords)
            {
                List<GasPipeSegmentKey> exchangers = record.HeatExchangeSegments;
                if (exchangers.Count == 0 || record.Segments.Count == 0)
                    continue;

                float networkCapacity = record.GetHeatCapacity(_specificHeats, _gasTypeCount);
                if (networkCapacity <= 0f)
                    continue;

                // Each segment holds its share of the network by volume; every segment is the same size.
                float segmentCapacity = networkCapacity / record.Segments.Count;
                float pipeTemperature = record.Temperature;
                float netHeat = 0f;

                for (int i = 0; i < exchangers.Count; i++)
                {
                    TileCoord coord = exchangers[i].Coord;
                    float surroundingTemperature;
                    float surroundingCapacity;
                    bool space;

                    if (!_turf.TryGetCellHeat(coord, out surroundingTemperature, out surroundingCapacity, out bool vacuum))
                    {
                        // No simulated cell here is open space; a wall-filled cell gives nothing.
                        if (_turf.TryGetCellIndex(coord, out _))
                            continue;

                        space = true;
                    }
                    else
                    {
                        space = vacuum;
                    }

                    if (space)
                    {
                        surroundingTemperature = AtmosConstants.SpaceTemperature;
                        surroundingCapacity = AtmosPipeHeatExchange.SpaceHeatCapacity;
                    }

                    float heat = AtmosPipeHeatExchange.SegmentHeatFlow(
                        pipeTemperature,
                        segmentCapacity,
                        surroundingTemperature,
                        surroundingCapacity,
                        deltaTime);

                    if (heat == 0f)
                        continue;

                    netHeat += heat;
                    if (!space)
                        _turf.AddHeat(coord, -heat);
                }

                if (netHeat != 0f)
                    record.Temperature = Mathf.Max(0f, pipeTemperature + netHeat / networkCapacity);
            }
        }

        private float GetSpecificHeat(GasId gasId)
        {
            if (_specificHeats == null || gasId.Value >= _specificHeats.Length)
                return 1f;

            float value = _specificHeats[gasId.Value];
            return value > 0f ? value : 1f;
        }
    }
}
