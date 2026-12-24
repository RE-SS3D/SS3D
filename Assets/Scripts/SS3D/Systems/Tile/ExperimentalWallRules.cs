using System;
using System.Collections.Generic;
using System.Linq;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// The dual-grid walls (<see cref="Connections.DualGrid.DualGridWallConnector"/>) don't join the classic walls, so a map
    /// takes one set or the other: maps tagged <see cref="MapTag"/> take only the dual-grid walls, every other map only the
    /// classic ones. The classic walls are retired (owner, 2026-12-24): the map editor never offers them, a new map is
    /// tagged (<see cref="UseDualGrid"/>), and a user map without the tag is converted as it loads
    /// (<see cref="DualGridMapConversion.ForLoading"/>). Only test fixtures still stand on them. Read by the build check (<see cref="TileMap.EvaluateBuild"/>, which the map
    /// editor's ghosts and the server both run), by the map editor library, and by construction, whose ladder names the
    /// classic wall and window (<see cref="ForMap"/>, <see cref="ClassicFor"/>). By asset name, like the window and sandbox
    /// rules; <c>ExperimentalWallRulesTests</c> checks the classic set against the prefabs.
    /// </summary>
    public static class ExperimentalWallRules
    {
        /// <summary>The station template tag (saved in the <c>map-info</c> chunk) that switches a map to dual-grid walls.</summary>
        public const string MapTag = "experimental_walls";

        /// <summary>Dual-grid wall tile assets are named with this prefix.</summary>
        public const string DualGridPrefix = "DualGrid";

        /// <summary>The tile assets drawn by the classic wall connector (<c>WallAdjacencyConnector</c>).</summary>
        public static readonly IReadOnlyCollection<string> ClassicWalls = new HashSet<string>(StringComparer.Ordinal)
        {
            "SteelWall",
            "SteelWallReinforced",
            "SteelWindow",
            "SteelWindowReinforced",
        };

        /// <summary>Tags <paramref name="map"/> for the dual-grid walls, keeping its other tags. For a map that starts empty.</summary>
        public static void UseDualGrid(TileMap map) => map.Tags.Set(map.Tags.All.Append(MapTag).ToArray());

        public static bool IsDualGridWall(string assetName) =>
            assetName != null && assetName.StartsWith(DualGridPrefix, StringComparison.Ordinal);

        public static bool IsClassicWall(string assetName) =>
            assetName != null && ((HashSet<string>)ClassicWalls).Contains(assetName);

        /// <summary>Whether <paramref name="assetName"/> may be built on a map with or without the tag.</summary>
        public static bool AllowedOn(string assetName, bool experimentalWallsMap) =>
            experimentalWallsMap ? !IsClassicWall(assetName) : !IsDualGridWall(assetName);

        /// <summary>
        /// What to build for <paramref name="assetName"/> on a map with or without the tag: on a tagged map a classic wall
        /// becomes its dual-grid counterpart (<see cref="DualGridMapConversion.Replacement"/>), so construction's "Weld
        /// seams" and "Fit pane" build the map's own set. Anything else is returned as it is.
        /// </summary>
        public static string ForMap(string assetName, bool experimentalWallsMap) =>
            experimentalWallsMap && IsClassicWall(assetName) ? DualGridMapConversion.Replacement(assetName) : assetName;

        /// <summary>
        /// The classic wall a dual-grid wall stands in for (<see cref="DualGridMapConversion.Replacement"/> backwards), so
        /// construction steps that name the classic wall or window take its dual-grid counterpart too. A dual-grid piece
        /// with no classic counterpart (the glass panel, the grille) and anything else are returned as they are.
        /// </summary>
        public static string ClassicFor(string assetName)
        {
            if (!IsDualGridWall(assetName))
                return assetName;

            foreach (string classic in ClassicWalls)
            {
                if (string.Equals(DualGridMapConversion.Replacement(classic), assetName, StringComparison.Ordinal))
                    return classic;
            }

            return assetName;
        }
    }
}
