using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.Disposal;

namespace SS3D.Systems.Tile.Connections
{
    /// <summary>Two disposal pipes join where each is open toward the other (/tg/ <c>dpdir</c>).</summary>
    public sealed class DisposalPipeConnectionRule : IConnectionRule
    {
        private readonly DisposalPipeAdjacencyConnector _connector;

        public DisposalPipeConnectionRule(DisposalPipeAdjacencyConnector connector)
        {
            _connector = connector;
        }

        public bool IsConnected(PlacedTileObject self, PlacedTileObject neighbour)
        {
            if (self == null || neighbour == null || _connector == null
                || !neighbour.TryGetComponent(out DisposalPipeAdjacencyConnector other))
            {
                return false;
            }

            return self.NeighbourAtDirectionOf(neighbour, out Direction direction)
                && DisposalPipeRouting.Has(_connector.Ends, direction)
                && DisposalPipeRouting.Has(other.Ends, TileHelper.GetOpposite(direction));
        }

        public static bool TryGetDisposalElementAbovePipe(TileMap map, PlacedTileObject pipe, out IDisposalElement disposalFurniture)
        {
            disposalFurniture = null;
            if (map == null || pipe == null)
                return false;

            TileChunk currentChunk = map.GetChunk(TileFootprint.Position(map, pipe));
            if (currentChunk == null)
                return false;

            SingleTileLocation furnitureLocation = (SingleTileLocation)currentChunk.GetTileLocation(
                TileLayer.FurnitureBase, pipe.Origin.x, pipe.Origin.y);
            disposalFurniture = furnitureLocation.PlacedObject != null
                ? furnitureLocation.PlacedObject.GetComponent<IDisposalElement>()
                : null;
            return disposalFurniture != null;
        }
    }
}
