using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// Server-side gas pipe network bulk simulation and turf interface transfers. Every move between a network and a cell goes
    /// through the exchange ledger (2026-12_matter-model.md, Decision 73), the networks bound as <see cref="PipeReservoirs"/>.
    /// </summary>
    public sealed class AtmosPipeSimulation
    {
        /// <summary>Share of the gap to its rooms' temperature a network closes a second, as a handheld tank does.</summary>
        public const float ThermalConductionRate = HandheldTankRules.ThermalConductionRate;

        private readonly GasPipeNetworkRegistry _registry;
        private readonly AtmosLedgerSite _cells;
        private readonly AtmosSimulation _turf;
        private readonly PipeReservoirs _reservoirs;
        private MatterLedger _boundTo;
        private readonly int _gasTypeCount;
        private readonly AtmosPipeObserver _observer;

        public GasPipeNetworkRegistry Registry => _registry;

        /// <summary>Bit n is set when gas id n is toxic, for a scrubber's Toxins setting.</summary>
        public ulong ToxicGases { get; }

        /// <summary>How many gas slots a network holds.</summary>
        public int GasTypeCount => _gasTypeCount;

        public AtmosPipeSimulation(
            GasPipeNetworkRegistry registry,
            AtmosLedgerSite cells,
            int gasTypeCount,
            AtmosPipeObserver observer,
            ulong? toxicGases = null)
        {
            _registry = registry;
            _cells = cells;
            _turf = cells.Simulation;
            _reservoirs = new PipeReservoirs(registry, cells);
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
            UpdateNetworkTemperatures(deltaTime);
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
            MatterLedger ledger = BoundLedger();
            ushort reagent = _cells.ReagentOf(gasId.Value);
            if (requestedMoles <= 0f
                || ledger == null
                || reagent == ReagentRegistry.None
                || networkId.IsNone
                || gasId.Value >= _gasTypeCount
                || !_registry.TryGetNetwork(networkId, out _)
                || !_cells.TryGetSite(turfCell, out MatterSite cell))
            {
                return false;
            }

            MatterSite pipe = PipeReservoirs.Network(networkId);
            switch (direction)
            {
                case PipeTransferDirection.ToNetwork:
                    actuallyMoved = ledger.TransferNow(cell, pipe, reagent, requestedMoles);
                    break;
                case PipeTransferDirection.ToTurf:
                    actuallyMoved = ledger.TransferNow(pipe, cell, reagent, requestedMoles);
                    break;
                default:
                    return false;
            }

            if (actuallyMoved <= 0f)
                return false;

            _turf.ActivateRegion(turfCell, 1);
            return true;
        }

        public float GetTotalMolesAcrossNetworks()
        {
            float total = 0f;
            foreach (GasPipeNetworkRecord record in _registry.NetworkRecords)
                total += record.GetTotalMoles(_gasTypeCount);

            return total;
        }

        /// <summary>The ledger the cells use, with the networks bound to it (rebound when the ledger changes).</summary>
        private MatterLedger BoundLedger()
        {
            MatterLedger ledger = _cells.Ledger;
            if (ledger != null && !ReferenceEquals(ledger, _boundTo))
            {
                ledger.Bind(MatterSiteKind.Pipe, _reservoirs);
                _boundTo = ledger;
            }

            return ledger;
        }

        // A removed segment's gas goes to its tile through the ledger; with no cell there it goes to space.
        private void ReleaseRemovedSegmentGas()
        {
            IReadOnlyList<PipeGasRelease> releases = _registry.PendingReleases;
            MatterLedger ledger = BoundLedger();
            for (int i = 0; i < releases.Count && ledger != null; i++)
            {
                PipeGasRelease release = releases[i];
                MatterSite from = PipeReservoirs.Release(i);
                MatterSite to = _cells.TryGetSite(release.Coord, out MatterSite cell) ? cell : MatterSite.External(MatterAccount.Space);
                for (int gasId = 0; gasId < _gasTypeCount && gasId < release.Moles.Length; gasId++)
                {
                    ushort reagent = _cells.ReagentOf(gasId);
                    if (release.Moles[gasId] > 0f && reagent != ReagentRegistry.None)
                        ledger.TransferNow(from, to, reagent, release.Moles[gasId]);
                }

                _turf.ActivateRegion(release.Coord, 1);
            }

            _registry.ClearPendingReleases();
        }

        // A network closes the gap to the mean temperature of the tiles its segments run under: the pipe walls are the station's
        // structure at the room's temperature, so the heat comes from or goes to the structure account through the ledger. It
        // takes seconds, so gas that arrives hot, or burns in the line, stays hot a while (2026-12_matter-model.md Decision
        // 100). An empty network holds no heat and just takes the reading.
        private void UpdateNetworkTemperatures(float deltaTime)
        {
            float share = 1f - Mathf.Exp(-ThermalConductionRate * deltaTime);
            MatterLedger ledger = BoundLedger();
            foreach (GasPipeNetworkRecord record in _registry.NetworkRecords)
            {
                if (record.Segments.Count == 0)
                    continue;

                float sumTemperature = 0f;
                int sampleCount = 0;

                foreach (GasPipeSegmentKey segment in record.Segments)
                {
                    if (_turf.TryGetCellTemperature(segment.Coord, out float temperature))
                    {
                        sumTemperature += temperature;
                        sampleCount++;
                    }
                }

                if (sampleCount == 0)
                    continue;

                float target = sumTemperature / sampleCount;
                MatterSite pipe = PipeReservoirs.Network(record.Id);
                if (!_reservoirs.TryGetHeat(pipe.Index, out float kelvin, out float capacity))
                {
                    record.Temperature = target;
                    continue;
                }

                float joules = (target - kelvin) * capacity * share;
                MatterSite structure = MatterSite.External(MatterAccount.Structure);
                if (ledger == null)
                    continue;
                if (joules > 0f)
                    ledger.HeatNow(structure, pipe, joules);
                else if (joules < 0f)
                    ledger.HeatNow(pipe, structure, -joules);
            }
        }
    }
}
