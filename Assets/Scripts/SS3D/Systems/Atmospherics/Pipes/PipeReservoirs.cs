using System.Collections.Generic;
using SS3D.Systems.Substances;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// Gas pipe networks as the exchange ledger sees them (2026-12_matter-model.md, Decision 73): a site per network, by its id,
    /// holding moles per gas slot at one temperature. A removed segment's share of its network waits as a release site
    /// (<see cref="ReleaseBase"/> + its place in <see cref="GasPipeNetworkRegistry.PendingReleases"/>) until the pipe tick
    /// lets it onto its tile; a release gives gas and takes none.
    /// </summary>
    public sealed class PipeReservoirs : IReactiveReservoirs
    {
        /// <summary>Release sites start past every network id (ids are 16-bit).</summary>
        public const int ReleaseBase = 0x10000;

        private readonly GasPipeNetworkRegistry _registry;
        private readonly AtmosLedgerSite _cells;

        public PipeReservoirs(GasPipeNetworkRegistry registry, AtmosLedgerSite cells)
        {
            _registry = registry;
            _cells = cells;
        }

        public static MatterSite Network(GasPipeNetworkId id) => MatterSite.Pipe(id.Value);

        public static MatterSite Release(int pending) => MatterSite.Pipe(ReleaseBase + pending);

        /// <inheritdoc/>
        public void CopySites(List<int> into)
        {
            foreach (GasPipeNetworkRecord network in _registry.NetworkRecords)
            {
                into.Add(network.Id.Value);
            }
        }

        /// <inheritdoc/>
        public double Total(ushort reagent)
        {
            int gas = _cells.GasOf(reagent);
            double total = 0d;
            if (gas < 0)
            {
                return total;
            }

            foreach (GasPipeNetworkRecord network in _registry.Networks.Values)
            {
                total += gas < network.Moles.Length ? network.Moles[gas] : 0f;
            }

            foreach (PipeGasRelease release in _registry.PendingReleases)
            {
                total += release.Moles != null && gas < release.Moles.Length ? release.Moles[gas] : 0f;
            }

            return total;
        }

        public float Available(int site, ushort reagent)
        {
            int gas = _cells.GasOf(reagent);
            return gas >= 0 && TryGetMix(site, out float[] moles, out _) && gas < moles.Length ? moles[gas] : 0f;
        }

        public bool Accepts(int site, ushort reagent)
        {
            int gas = _cells.GasOf(reagent);
            return gas >= 0 && TryGetNetwork(site, out GasPipeNetworkRecord network) && gas < network.Moles.Length;
        }

        public float Take(int site, ushort reagent, float moles)
        {
            int gas = _cells.GasOf(reagent);
            if (gas < 0 || !TryGetMix(site, out float[] mix, out float kelvin) || gas >= mix.Length)
            {
                return 0f;
            }

            float joules = GasSlotMixHeat.Take(mix, kelvin, gas, moles, _cells);
            if (TryGetNetwork(site, out GasPipeNetworkRecord network) && network.GetTotalMoles(mix.Length) <= 0f)
            {
                network.Temperature = AtmosConstants.StandardTemperature;
            }

            return joules;
        }

        public void Put(int site, ushort reagent, float moles, float joules)
        {
            int gas = _cells.GasOf(reagent);
            if (gas >= 0 && moles > 0f && TryGetNetwork(site, out GasPipeNetworkRecord network) && gas < network.Moles.Length)
            {
                network.Temperature = GasSlotMixHeat.Put(network.Moles, network.Temperature, gas, moles, joules, _cells);
            }
        }

        public float HeatOf(int site, ushort reagent, float moles, float kelvin)
        {
            int gas = _cells.GasOf(reagent);
            return gas >= 0 ? moles * _cells.SpecificHeat(gas) * kelvin : 0f;
        }

        public bool TryGetHeat(int site, out float kelvin, out float capacity)
        {
            kelvin = 0f;
            capacity = 0f;
            if (!TryGetMix(site, out float[] moles, out kelvin))
            {
                return false;
            }

            capacity = GasSlotMixHeat.Capacity(moles, _cells);
            return capacity > 0f;
        }

        public void AddHeat(int site, float joules)
        {
            if (TryGetNetwork(site, out GasPipeNetworkRecord network) && TryGetHeat(site, out float kelvin, out float capacity))
            {
                network.Temperature = kelvin + joules / capacity;
            }
        }

        private bool TryGetNetwork(int site, out GasPipeNetworkRecord network)
        {
            network = null;
            return site > GasPipeNetworkId.NoneValue && site < ReleaseBase
                && _registry.TryGetNetwork(new GasPipeNetworkId((ushort)site), out network);
        }

        private bool TryGetMix(int site, out float[] moles, out float kelvin)
        {
            if (TryGetNetwork(site, out GasPipeNetworkRecord network))
            {
                moles = network.Moles;
                kelvin = network.Temperature;
                return true;
            }

            int pending = site - ReleaseBase;
            if (pending >= 0 && pending < _registry.PendingReleases.Count)
            {
                PipeGasRelease release = _registry.PendingReleases[pending];
                moles = release.Moles;
                kelvin = release.Temperature;
                return moles != null;
            }

            moles = null;
            kelvin = 0f;
            return false;
        }
    }
}
