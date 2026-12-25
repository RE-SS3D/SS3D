using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// What a tile works out again from its own map when something lands on or leaves it. <see cref="TileMap"/> runs it wherever
    /// its registration changes, on the server and on remote clients alike, so none of it is synced or saved.
    /// </summary>
    internal static class TileCellSettling
    {
        public static void Settle(TileMap map, TileLayer changed, Vector3 cell)
        {
            // Each pane takes the corners its neighbours leave it.
            if (changed == TileLayer.GlassPane)
                GlassPaneShape.RefreshCell(map, cell);

            FurnitureStacking.Settle(map, changed, cell);
        }
    }
}
