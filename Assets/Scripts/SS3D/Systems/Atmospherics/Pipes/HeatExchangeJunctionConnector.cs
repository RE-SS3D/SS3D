using SS3D.Systems.Tile.Connections;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// The heat-exchange junction's connector: it links like any Surface pipe, but keeps its one mesh turned the way it
    /// was placed, so the heat-exchange end stays in front (<see cref="HeatExchangeJunction"/>).
    /// </summary>
    public sealed class HeatExchangeJunctionConnector : SimpleAdjacencyConnector
    {
        protected override void ApplyEngineConnections(byte connections)
        {
        }

        protected override void ConfigureAdjacencyView()
        {
        }
    }
}
