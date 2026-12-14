using System.Collections.Generic;

namespace SS3D.Systems.Tile.Connections
{
    /// <summary>
    /// A connector whose <see cref="IAdjacencyConnector.GetNeighbours"/> reaches past the tiles round it: an electric
    /// device's neighbours are its whole cable run, for the electric graph. When it comes off the map only the objects
    /// round it redraw, so <see cref="TileMap"/> asks for those instead. An APC's run flood cost ~18 ms a removal.
    /// </summary>
    public interface IAdjacencyClearNeighbours
    {
        /// <summary>The neighbours whose connections can change when this object goes: those on its tile and beside it.</summary>
        List<PlacedTileObject> GetClearNeighbours();
    }
}
