using System.Collections.Generic;

namespace SS3D.Systems.Tile.TileMapCreator
{
    /// <summary>The toast after a placement drag skipped tiles (<see cref="ConstructionHologramManager"/>).</summary>
    internal static class MapEditorPlacementToast
    {
        public static string Skipped(int skipped, int placed, List<string> skipMessages)
        {
            if (skipMessages.Count == 0)
                return skipped == 1 ? "Cannot place here" : $"Skipped {skipped} tiles";

            if (placed == 0 && skipped == 1)
                return skipMessages[0];

            if (skipMessages.Count == 1)
                return $"Skipped {skipped} tiles: {skipMessages[0]}";

            return $"Skipped {skipped} tiles: {string.Join("; ", skipMessages)}";
        }
    }
}
