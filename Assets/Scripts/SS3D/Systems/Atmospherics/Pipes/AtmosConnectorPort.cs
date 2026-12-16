using SS3D.Systems.Atmospherics.Canisters;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// The end of a Surface run a canister fastens to (atmospherics.md §6, /tg/
    /// <c>portables_connector.dm</c>). While one is fastened its gas is part of the line. Needs no
    /// power and has no switch.
    /// </summary>
    public sealed class AtmosConnectorPort : AtmosUnaryDeviceBase
    {
        private CanisterContents _attached;

        public bool IsOccupied => _attached != null;

        /// <summary>Server: makes <paramref name="canister"/> part of the line. False when another is fastened.</summary>
        public bool ServerAttach(CanisterContents canister)
        {
            if (canister == null || (_attached != null && _attached != canister))
                return false;

            _attached = canister;
            canister.Pooled = true;
            return true;
        }

        /// <summary>Server: lets <paramref name="canister"/> go, keeping the gas it holds now.</summary>
        public void ServerDetach(CanisterContents canister)
        {
            if (_attached != canister || canister == null)
                return;

            _attached = null;
            canister.Pooled = false;
        }

        protected override bool ShouldAnimateWhileIdle() => false;

        protected override bool RunUnaryTick(AtmosPipeSimulation pipeSimulation, GasPipeNetworkRecord network, float deltaTime)
        {
            if (_attached == null)
                return false;

            float before = network.GetTotalMoles(pipeSimulation.GasTypeCount);
            AtmosCanisterPooling.Pool(pipeSimulation, network, _attached);
            return System.Math.Abs(network.GetTotalMoles(pipeSimulation.GasTypeCount) - before)
                > AtmosPortConstants.FlowingMolesThreshold;
        }
    }
}
