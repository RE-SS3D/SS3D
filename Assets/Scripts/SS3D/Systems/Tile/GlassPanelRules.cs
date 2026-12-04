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
    /// with the glass, or only the piece picked in the library (<c>MapEditorDeleteTargeting</c>). By asset name, like the window and
    /// experimental wall rules.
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

        public static bool IsGlassPanel(string assetName) => string.Equals(assetName, GlassPanel, StringComparison.Ordinal);

        public static bool IsGrille(string assetName) => string.Equals(assetName, Grille, StringComparison.Ordinal);

        public static bool IsSet(string assetName) => string.Equals(assetName, Set, StringComparison.Ordinal);

        /// <summary>Whether a wall named <paramref name="wallName"/> takes a grille in its cell: the glass panel, or the set's ghost.</summary>
        public static bool TakesGrille(string wallName) => IsGlassPanel(wallName) || IsSet(wallName);
    }
}
