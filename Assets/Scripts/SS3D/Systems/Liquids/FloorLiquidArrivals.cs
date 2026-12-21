using SS3D.Core;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Client: has the liquid on a floor tile look for its ground again as the floor spawns. The server sends a joiner the
    /// liquid at once, and floors only as they come within its area of interest, so liquid that came first found nothing to
    /// lie on.
    /// </summary>
    internal sealed class FloorLiquidArrivals
    {
        private TileSubSystem _tiles;

        public void Watch()
        {
            Stop();
            if (SubSystems.TryGet(out _tiles))
            {
                _tiles.ClientPlacedObjectStarted += OnTileObjectArrived;
            }
        }

        public void Stop()
        {
            // Not Unity's null: a destroyed subsystem still holds the handler.
            if (_tiles is not null)
            {
                _tiles.ClientPlacedObjectStarted -= OnTileObjectArrived;
                _tiles = null;
            }
        }

        private static void OnTileObjectArrived(PlacedTileObject placed)
        {
            if (FloorLiquidGround.IsFloor(placed))
            {
                FloorLiquidMeshes.FloorArrived(new TileCoord(placed.MapId, placed.WorldOrigin));
            }
        }
    }
}
