using System.Collections.Generic;

namespace SS3D.Systems.Tile.Connections
{
    /// <summary>
    /// The neighbours a removal redraws: those round it when the connector says so (<see cref="IAdjacencyClearNeighbours"/>),
    /// else all it reports. A neighbour on <see cref="TileRemovalSchedule"/> is skipped by <see cref="TileMap"/>: it is going
    /// too, a few frames on, so its joins are never seen.
    /// </summary>
    public static class AdjacencyResetNeighbours
    {
        public static List<PlacedTileObject> Of(IAdjacencyConnector connector) =>
            connector is IAdjacencyClearNeighbours near ? near.GetClearNeighbours() : connector.GetNeighbours();
    }
}
