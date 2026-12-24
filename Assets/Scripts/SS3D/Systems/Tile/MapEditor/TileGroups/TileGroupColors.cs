using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.TileGroups
{
    /// <summary>The colour of each kind of cell, the same in a group's thumbnail and in its preview on the map.</summary>
    internal static class TileGroupColors
    {
        /// <summary>The same kinds drawn small and solid, from above, in a template's picture; clear where nothing stands.</summary>
        public static Color32 InPicture(TileGroupCellKind kind) => kind switch
        {
            TileGroupCellKind.Wall => new Color32(170, 177, 186, 255),
            TileGroupCellKind.Window => new Color32(143, 212, 242, 255),
            TileGroupCellKind.Door => new Color32(217, 178, 58, 255),
            TileGroupCellKind.Seat => new Color32(75, 134, 196, 255),
            TileGroupCellKind.Object => new Color32(124, 132, 144, 255),
            TileGroupCellKind.Floor => new Color32(74, 80, 90, 255),
            _ => new Color32(0, 0, 0, 0),
        };

        /// <summary>The line between two tiles of a picture's floor.</summary>
        public static readonly Color32 PictureGrid = new(56, 61, 69, 255);

        public static Color Of(TileGroupCellKind kind) => kind switch
        {
            TileGroupCellKind.Wall => new Color(0.86f, 0.92f, 1f, 0.62f),
            TileGroupCellKind.Door => new Color(1f, 0.76f, 0.3f, 0.6f),
            TileGroupCellKind.Window => new Color(0.42f, 0.78f, 1f, 0.56f),
            TileGroupCellKind.Seat => new Color(0.36f, 0.6f, 1f, 0.6f),
            TileGroupCellKind.Object => new Color(0.55f, 0.95f, 0.5f, 0.56f),
            TileGroupCellKind.Floor => new Color(0.35f, 0.92f, 0.4f, 0.36f),

            // Open space that clears what it lands on.
            TileGroupCellKind.Empty => new Color(1f, 0.3f, 0.3f, 0.26f),
            _ => Color.clear,
        };
    }
}
