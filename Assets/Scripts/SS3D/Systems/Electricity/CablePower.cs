using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using System.Collections.Generic;

namespace SS3D.Systems.Electricity
{
    /// <summary>What a cable run carries now, for a multitool and for whether touching it shocks.</summary>
    public readonly struct CableReading
    {
        /// <summary>What the generators produce plus what the SMES units can put out: in a blackout the SMES is the supply.</summary>
        public readonly float SupplyKw;
        public readonly float DemandKw;
        public readonly float StoredKwh;
        public readonly float CapacityKwh;

        /// <summary>A generator is producing, or an SMES that is switched on holds charge (/tg/'s <c>powernet.avail</c>).</summary>
        public bool IsLive => SupplyKw > 0f;

        public CableReading(float supplyKw, float demandKw, float storedKwh, float capacityKwh)
        {
            SupplyKw = supplyKw;
            DemandKw = demandKw;
            StoredKwh = storedKwh;
            CapacityKwh = capacityKwh;
        }
    }

    /// <summary>
    /// Server: reads a laid cable's circuit off <see cref="ElectricitySubSystem"/>: what the run carries, and whether touching
    /// it shocks. Every cable is a registered device, so it is on a circuit from the grid's next rebuild.
    /// </summary>
    public static class CablePower
    {
        /// <summary>Server: what the run <paramref name="cable"/> is on carries. False while the grid hasn't taken it in yet (a tick).</summary>
        public static bool TryRead(ElectricitySubSystem power, PlacedTileObject cable, out CableReading reading)
        {
            reading = default;
            if (power == null || cable == null || !cable.TryGetComponent(out IElectricDevice device))
                return false;

            Circuit circuit = power.TryGetCircuitForDevice(device);
            if (circuit == null)
                return false;

            float demandKw = 0f;
            foreach (IPowerConsumer consumer in circuit.GetConsumers())
            {
                // An area's machines are counted under its APC below, wherever they stand.
                if (!power.IsIndexedAreaScopedConsumer(consumer))
                    demandKw += consumer.PowerNeeded;
            }

            foreach (IApcChannelSource apc in circuit.ApcChannelSources)
            {
                if (power.TryGetApcCircuitStats(apc, null, out CircuitStats stats))
                    demandKw += stats.TotalDemandKw;
            }

            circuit.ReadStorage(power.TickSeconds, out float storedKwh, out float capacityKwh, out float storageKw);
            reading = new CableReading(circuit.GetProducerSupplyKw() + storageKw, demandKw, storedKwh, capacityKwh);
            return true;
        }

        /// <summary>
        /// Server: touching <paramref name="cable"/> shocks. One laid this tick is on no circuit yet, so it goes by what
        /// it joins.
        /// </summary>
        public static bool IsLive(ElectricitySubSystem power, PlacedTileObject cable)
        {
            if (TryRead(power, cable, out CableReading own))
                return own.IsLive;

            List<PlacedTileObject> joined = ElectricNeighbourLookup.GetNearNeighbours(cable);
            foreach (PlacedTileObject neighbour in joined)
            {
                if (TryRead(power, neighbour, out CableReading reading) && reading.IsLive)
                    return true;
            }

            return false;
        }
    }
}
