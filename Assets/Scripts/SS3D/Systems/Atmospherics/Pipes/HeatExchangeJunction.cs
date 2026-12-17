using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// The heat-exchange junction (SS3D-Art <c>HEPipeMerger</c>, /tg/ <c>heat_exchanging/junction.dm</c>): the only place a
    /// heat-exchange run meets an insulated one. Its front end takes a heat-exchange pipe, its back end a plain Surface
    /// pipe, and its sides nothing. Without it the two kinds stay apart, visually and for the gas network
    /// (<see cref="Joins"/>, read by <c>PipeConnectionRule</c>). The junction itself is insulated.
    /// </summary>
    public sealed class HeatExchangeJunction : MonoBehaviour
    {
        private enum End
        {
            None,
            Plain,
            HeatExchange,
        }

        /// <summary>Whether two neighbouring Surface pipes' facing ends are of one kind: heat exchange, or plain.</summary>
        public static bool Joins(PlacedTileObject self, PlacedTileObject neighbour)
        {
            if (self == null || neighbour == null || !self.NeighbourAtDirectionOf(neighbour, out Direction toward))
                return true;

            End mine = EndOf(self, toward);
            return mine != End.None && mine == EndOf(neighbour, TileHelper.GetOpposite(toward));
        }

        private static End EndOf(PlacedTileObject pipe, Direction toward)
        {
            if (pipe.TryGetComponent(out HeatExchangeJunction _))
            {
                if (toward == pipe.Direction)
                    return End.HeatExchange;

                return toward == TileHelper.GetOpposite(pipe.Direction) ? End.Plain : End.None;
            }

            return pipe.TryGetComponent(out HeatExchangePipe _) ? End.HeatExchange : End.Plain;
        }
    }
}
