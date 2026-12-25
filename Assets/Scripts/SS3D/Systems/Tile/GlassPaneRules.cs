using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// The glass pane (owner, 2026-12-24: "a glass panel that sits in an empty tile, in any of 4 directions"): thin glass on
    /// one side of an open tile, up to four to a tile, each its own object on <see cref="TileLayer.GlassPane"/> facing its
    /// side. It closes only that side: people, shots, air, liquids and blasts stop at it, sight passes, and whatever else
    /// stands on the tile stays (<see cref="TileOccupancy.PaneEdges"/>). Never on a wall's, window's or door's tile, though a
    /// firelock may share one (<see cref="BuildChecker"/>). Panes that meet at a corner share its pin (<see cref="PieceFor"/>).
    /// </summary>
    public static class GlassPaneRules
    {
        /// <summary>The tile asset's name.</summary>
        public const string AssetName = "GlassPane";

        /// <summary>How far the pane stands from its tile's centre.</summary>
        public const float EdgeOffset = 0.45f;

        /// <summary>The four sides, clockwise from north.</summary>
        public static readonly IReadOnlyList<Direction> Sides = new Direction[] { Direction.North, Direction.East, Direction.South, Direction.West };

        public static bool IsPane(string assetName) => string.Equals(assetName, AssetName, StringComparison.Ordinal);

        /// <summary><paramref name="side"/>'s bit, as in <see cref="TileOccupancy.BlockedEdges"/>: bit 0 north, then clockwise.</summary>
        public static byte Edge(Direction side) => (byte)(1 << ((int)side / 2));

        /// <summary>The side of a tile that a one-tile straight step (x east, y north) leaves through.</summary>
        public static Direction SideToward(Vector2Int step) =>
            step.x != 0 ? (step.x > 0 ? Direction.East : Direction.West) : (step.y > 0 ? Direction.North : Direction.South);

        /// <summary>The sides of <paramref name="panes"/> that hold a pane, as edge bits.</summary>
        public static byte SidesAt(ITileLocation panes)
        {
            byte sides = 0;
            if (panes == null)
                return sides;

            foreach (Direction side in Sides)
            {
                if (panes.TryGetPlacedObject(out PlacedTileObject _, side))
                    sides |= Edge(side);
            }

            return sides;
        }

        /// <summary>
        /// Which cut the pane on <paramref name="side"/> takes when the tile's panes stand on <paramref name="sides"/>.
        /// Right and left as seen from the tile's middle, looking at the pane.
        /// </summary>
        public static GlassPanePiece PieceFor(byte sides, Direction side)
        {
            bool right = (sides & Edge(TileHelper.GetNextCardinalDir(side))) != 0;
            bool left = (sides & Edge(TileHelper.GetPreviousCardinalDir(side))) != 0;
            if (right && left)
                return GlassPanePiece.CornerBoth;

            return right ? GlassPanePiece.CornerRight : left ? GlassPanePiece.CornerLeft : GlassPanePiece.Alone;
        }
    }
}
