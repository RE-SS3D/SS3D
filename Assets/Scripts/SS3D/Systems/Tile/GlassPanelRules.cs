using System;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// The experimental glass panel and its grille are two pieces that may share a cell (owner, 2026-12-04: "the glass can
    /// stand on its own and the grille too"). The glass is a window on Turf, so air, sight and damage treat it like any
    /// window, and it breaks first: damage hits Turf before FurnitureBase (<c>StructuralIntegrityRules.TryGetTarget</c>).
    /// The grille stands on FurnitureBase, so it lets air and sight through, and the build check lets the two share a cell
    /// (<see cref="BuildChecker"/>). The map editor's set (<see cref="Set"/>) places both at once, and a wall painted over
    /// the grille clears it (<c>MapEditorPlacementRules.PaintsOverGrille</c>). Walls &amp; Windows' Delete takes the grille
    /// with the glass, or only the piece picked in the library (<c>MapEditorDeleteTargeting</c>). The shuttle window (owner,
    /// 2026-12-24) stands on the same grille and has a set of its own. By asset name, like the window and experimental wall
    /// rules.
    /// </summary>
    public static class GlassPanelRules
    {
        /// <summary>The glass on its own: a window on Turf.</summary>
        public const string GlassPanel = "DualGridGlassPanelWindow";

        /// <summary>The grille on its own, on FurnitureBase.</summary>
        public const string Grille = "DualGridGrille";

        /// <summary>
        /// The map editor's glass + grille set: a library entry and its ghost only. Placing it places the glass, then the
        /// grille under it (<c>MapEditorCommandFactory</c>).
        /// </summary>
        public const string Set = "DualGridGlassPanelGrille";

        /// <summary>The shuttle window: a hull-coloured frame and its glass in one piece on Turf, breaking as one.</summary>
        public const string ShuttleWindow = "DualGridShuttleWindow";

        /// <summary>The map editor's shuttle window + grille set, like <see cref="Set"/>.</summary>
        public const string ShuttleSet = "DualGridShuttleWindowGrille";

        private static readonly (string Glass, string Set)[] Pairs =
        {
            (GlassPanel, Set),
            (ShuttleWindow, ShuttleSet),
        };

        /// <summary>Whether <paramref name="assetName"/> is a window that stands on a grille: the glass panel or the shuttle window.</summary>
        public static bool IsGrilleGlass(string assetName) => SetOf(assetName) != null;

        public static bool IsGrille(string assetName) => string.Equals(assetName, Grille, StringComparison.Ordinal);

        public static bool IsSet(string assetName) => GlassOf(assetName) != null;

        /// <summary>The set that places <paramref name="glass"/> with its grille, or null when it stands on none.</summary>
        public static string SetOf(string glass)
        {
            foreach ((string pairGlass, string pairSet) in Pairs)
            {
                if (string.Equals(pairGlass, glass, StringComparison.Ordinal))
                    return pairSet;
            }

            return null;
        }

        /// <summary>The window <paramref name="set"/> places over the grille, or null when it is no set.</summary>
        public static string GlassOf(string set)
        {
            foreach ((string pairGlass, string pairSet) in Pairs)
            {
                if (string.Equals(pairSet, set, StringComparison.Ordinal))
                    return pairGlass;
            }

            return null;
        }

        /// <summary>Whether a wall named <paramref name="wallName"/> takes a grille in its cell: a window that stands on one, or its set's ghost.</summary>
        public static bool TakesGrille(string wallName) => IsGrilleGlass(wallName) || IsSet(wallName);
    }
}
