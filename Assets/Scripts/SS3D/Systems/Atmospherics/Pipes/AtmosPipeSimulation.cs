using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using System.Collections.Generic;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// Server-side gas pipe network bulk simulation and turf interface transfers. Every move between a network and a cell goes
    /// through the exchange ledger (2026-12_matter-model.md, Decision 73), the networks bound as <see cref="PipeReservoirs"/>.
    /// </summary>
    public sealed class AtmosPipeSimulation
    {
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

        /// <summary>The ledger every network is bound to, for a device that moves gas or heat in one; null before the server has one.</summary>
        public MatterLedger Ledger => BoundLedger();

        /// <summary>The cells, for the gas slots and specific heats the ledger moves gas by.</summary>
        public AtmosLedgerSite Cells => _cells;

        /// <summary>
        /// Heats <paramref name="network"/>'s gas by <paramref name="joules"/> from an External account, or cools it into the
        /// account when negative, through the ledger. An empty network holds no heat.
        /// </summary>
        public void AddHeat(GasPipeNetworkRecord network, float joules, MatterAccount account)
        {
            MatterSite pipe = PipeReservoirs.Network(network.Id);
            MatterSite external = MatterSite.External(account);
            if (joules > 0f)
                BoundLedger()?.HeatNow(external, pipe, joules);
            else if (joules < 0f)
                BoundLedger()?.HeatNow(pipe, external, -joules);
        }

        /// <summary>Brings <paramref name="network"/>'s gas to a temperature from an External account; an empty one stays as it is.</summary>
        public void SetKelvin(GasPipeNetworkRecord network, float kelvin, MatterAccount account)
        {
            if (_reservoirs.TryGetHeat(PipeReservoirs.Network(network.Id).Index, out float now, out float capacity))
                AddHeat(network, (kelvin - now) * capacity, account);
        }

        /// <summary>
        /// Pipes are insulated, as on /tg/: a network keeps its own temperature, and only its heat-exchange segments trade heat
        /// with the room or space around them (atmospherics.md §6). What a segment gives a room or takes from it goes cell to
        /// network through the ledger; what it sheds in the open goes to the space account.
        /// </summary>
        private void ExchangeHeat(float deltaTime)
        {
            MatterLedger ledger = BoundLedger();
            if (ledger == null)
                return;

            foreach (GasPipeNetworkRecord record in _registry.NetworkRecords)
            {
                List<GasPipeSegmentKey> exchangers = record.HeatExchangeSegments;
                MatterSite pipe = PipeReservoirs.Network(record.Id);
                if (exchangers.Count == 0 || !_reservoirs.TryGetHeat(pipe.Index, out float kelvin, out float capacity))
                    continue;

                // Each segment holds its share of the network by volume; every segment is the same size.
                float segmentCapacity = capacity / record.Segments.Count;
                float fromSpace = 0f;
                for (int i = 0; i < exchangers.Count; i++)
                {
                    TileCoord coord = exchangers[i].Coord;
                    bool isCell = _turf.TryGetCellHeat(coord, out float cellKelvin, out float cellCapacity, out bool vacuum);

                    // No simulated cell here is open space; a wall-filled cell gives nothing.
                    if (!isCell && _turf.TryGetCellIndex(coord, out _))
                        continue;

                    if (!isCell || vacuum)
                    {
                        fromSpace += AtmosPipeHeatExchange.SegmentHeatFlow(kelvin, segmentCapacity, AtmosConstants.SpaceTemperature,
                            AtmosPipeHeatExchange.SpaceHeatCapacity, deltaTime);
                        continue;
                    }

                    float heat = AtmosPipeHeatExchange.SegmentHeatFlow(kelvin, segmentCapacity, cellKelvin, cellCapacity, deltaTime);
                    if (heat == 0f || !_cells.TryGetSite(coord, out MatterSite cell))
                        continue;

                    if (heat > 0f)
                        ledger.HeatNow(cell, pipe, heat);
                    else
                        ledger.HeatNow(pipe, cell, -heat);
                }

                AddHeat(record, fromSpace, MatterAccount.Space);
            }
        }
    }
}
