using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.TileGroups
{
    /// <summary>The colour of each kind of cell, the same in a group's thumbnail and in its preview on the map.</summary>
    internal static class TileGroupColors
    {
        public static Color Of(TileGroupCellKind kind) => kind switch
        {
            TileGroupCellKind.Wall => new Color(0.86f, 0.92f, 1f, 0.62f),
            TileGroupCellKind.Door => new Color(1f, 0.76f, 0.3f, 0.6f),
            TileGroupCellKind.Floor => new Color(0.35f, 0.92f, 0.4f, 0.36f),

            // Open space that clears what it lands on.
            TileGroupCellKind.Empty => new Color(1f, 0.3f, 0.3f, 0.26f),
            _ => Color.clear,
        };
    }
}
