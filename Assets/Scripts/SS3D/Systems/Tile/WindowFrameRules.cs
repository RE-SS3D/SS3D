using System;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// The experimental dual-grid windows and the empty frame each leaves when its glass breaks (owner, 2026-12-05: the
    /// glass of a dual-grid window is damaged on its own, by where a hit lands). The glazed window's own integrity is its
    /// glass; its frame keeps a pool of its own (<c>WindowFrameIntegrity</c>). Breaking the glass swaps the tile for its
    /// frame, which carries the frame's integrity on; breaking the frame clears the tile. The frame keeps "Window" in its
    /// name so sight, mounts and the map editor treat it like the window it was, but it is steel to damage
    /// (<c>StructuralIntegrityRules</c>) and not airtight (<see cref="TileOccupancyEvaluator"/> reads its tile asset). By
    /// asset name, like the window and glass panel rules.
    /// </summary>
    public static class WindowFrameRules
    {
        /// <summary>The empty frame of <c>DualGridSteelWindow</c>.</summary>
        public const string Frame = "DualGridSteelWindowFrame";

        /// <summary>The empty frame of <c>DualGridSteelWindowReinforced</c>.</summary>
        public const string FrameReinforced = "DualGridSteelWindowFrameReinforced";

        /// <summary>Each glazed dual-grid window and its empty frame.</summary>
        public static readonly (string Window, string Frame)[] Pairs =
        {
            ("DualGridSteelWindow", Frame),
            ("DualGridSteelWindowReinforced", FrameReinforced),
        };

        public static bool IsEmptyFrame(string assetName) =>
            string.Equals(assetName, Frame, StringComparison.Ordinal)
            || string.Equals(assetName, FrameReinforced, StringComparison.Ordinal);

        /// <summary>The empty frame <paramref name="window"/> leaves when its glass breaks, or null for any other tile.</summary>
        public static string FrameOf(string window)
        {
            foreach ((string glazed, string frame) in Pairs)
            {
                if (string.Equals(glazed, window, StringComparison.Ordinal))
                    return frame;
            }

            return null;
        }

        /// <summary>The window glazing <paramref name="frame"/> gives back, or null for any other tile.</summary>
        public static string WindowOf(string frame)
        {
            foreach ((string glazed, string empty) in Pairs)
            {
                if (string.Equals(empty, frame, StringComparison.Ordinal))
                    return glazed;
            }

            return null;
        }
    }
}
