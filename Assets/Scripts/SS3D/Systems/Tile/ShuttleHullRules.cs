using System;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// The shuttle hull's walls and windows join each other and doors, never a station wall, window or girder (owner,
    /// 2026-12-24: "the Shuttle walls don't connect to normal walls in SS13"), so a docked shuttle stays a shape of its own.
    /// Read by the wall and grille rules and the map editor's ghosts. By asset name, like <see cref="GlassPanelRules"/>.
    /// </summary>
    public static class ShuttleHullRules
    {
        public const string Wall = "DualGridShuttleWall";

        /// <summary>Whether <paramref name="assetName"/> is a hull wall or window, or the window's set in the map editor.</summary>
        public static bool IsHull(string assetName) =>
            string.Equals(assetName, Wall, StringComparison.Ordinal)
            || string.Equals(assetName, GlassPanelRules.ShuttleWindow, StringComparison.Ordinal)
            || string.Equals(assetName, GlassPanelRules.ShuttleSet, StringComparison.Ordinal);

        /// <summary>Whether two walls stay apart: one is hull and the other isn't. Anything but two walls doesn't.</summary>
        public static bool KeepsApart(PlacedTileObject a, PlacedTileObject b) =>
            a != null && b != null && a.GenericType == TileObjectGenericType.Wall && b.GenericType == TileObjectGenericType.Wall
            && IsHull(a) != IsHull(b);

        /// <summary>Whether <paramref name="placed"/> is a hull wall or window. Asked at every look at a wall, so it reads no name.</summary>
        public static bool IsHull(PlacedTileObject placed) => placed.tileObjectSO != null && placed.tileObjectSO.IsHull;
    }
}
