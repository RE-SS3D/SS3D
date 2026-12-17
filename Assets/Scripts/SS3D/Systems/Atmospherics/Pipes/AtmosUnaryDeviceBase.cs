using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// A Surface device with one port, at the end of a run: the pipe comes in from behind it
    /// (connector port, thermomachine; atmospherics.md §6). It works on that one network.
    /// </summary>
    public abstract class AtmosUnaryDeviceBase : AtmosPortControllerBase, IPipePortDevice
    {
        private GasPipeNetworkId _portId = GasPipeNetworkId.None;
        private int _resolvedPortVersion = -1;

        public override TileLayer[] PipeLayers => AtmosDevicePipeResolver.InlineLayers;

        public TileLayer[] PortLines => PipeLayers;

        public bool HasPortToward(Direction direction) =>
            TileObject != null && AtmosDevicePipeResolver.HasUnaryPortToward(TileObject.Direction, direction);

        public override bool TryGetConnectedNetwork(out GasPipeNetworkId networkId)
        {
            networkId = _portId;
            return !networkId.IsNone;
        }

        protected abstract bool RunUnaryTick(AtmosPipeSimulation pipeSimulation, GasPipeNetworkRecord network, float deltaTime);

        protected sealed override bool RunPortTick(
            AtmosPipeSimulation pipeSimulation,
            AtmosSimulation turfSimulation,
            float deltaTime) =>
            pipeSimulation.Registry.TryGetNetwork(_portId, out GasPipeNetworkRecord network)
            && RunUnaryTick(pipeSimulation, network, deltaTime);

        protected override void ResolveConnectedNetwork()
        {
            if (!TryGetPipeContext(out TileMap map, out GasPipeNetworkRegistry registry))
                return;

            int topologyVersion = registry.TopologyVersion;
            if (_resolvedPortVersion == topologyVersion && registry.TryGetNetwork(_portId, out _))
                return;

            AtmosDevicePipeResolver.TryResolveUnaryNetwork(map, registry, OriginTile, TileObject.Direction, out _portId);
            _resolvedPortVersion = topologyVersion;
        }
    }
}
