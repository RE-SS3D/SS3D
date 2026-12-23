using System;
using System.Collections.Generic;
using SS3D.Systems.Liquids;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// The cleaner grenade's numbers and how its foam spreads (cleaning.md §3, /tg/'s
    /// <c>/obj/item/grenade/chem_grenade/cleaner</c>), apart from <see cref="CleanerFoam"/> so they can be tested alone.
    /// </summary>
    public static class CleanerFoamRules
    {
        /// <summary>/tg/ <c>det_time</c>.</summary>
        public const float FuseSeconds = 5f;

        /// <summary>What a screwdriver sets the fuse to, and back.</summary>
        public const float ShortFuseSeconds = 3f;

        /// <summary>What /tg/'s 40 units of fluorosurfactant and water make: a tile still spreads at this many, so a few more get foam.</summary>
        public const int Tiles = 80;

        /// <summary>How long the foam lies on a tile from when it gets there, so it goes from the middle outward.</summary>
        public const float LifeSeconds = 8f;

        /// <summary>How long it takes to reach the next tile out.</summary>
        public const float SecondsPerTile = 0.2f;

        /// <summary>Seconds between two washes of who and what stands in it, for who walks in later.</summary>
        public const float WashSeconds = 0.5f;

        /// <summary>A body moving this fast (m/s) slips on it, as on a peel: walking is no protection.</summary>
        public const float SlipSpeed = 0.6f;

        /// <summary>
        /// The tiles foam from <paramref name="start"/> covers, nearest first, each with how many tiles out it is, edge to edge,
        /// as long as there are no more than <paramref name="limit"/> when a tile's turn comes, wherever <paramref name="canSpread"/> lets it out of a tile by a side
        /// (0 +Z, 1 +X, 2 -Z, 3 -X).
        /// </summary>
        public static List<(TileCoord Tile, int Step)> Spread(TileCoord start, int limit, Func<TileCoord, int, bool> canSpread)
        {
            List<(TileCoord Tile, int Step)> covered = new() { (start, 0) };
            HashSet<TileCoord> seen = new() { start };
            for (int next = 0; next < covered.Count && covered.Count <= limit; next++)
            {
                (TileCoord tile, int step) = covered[next];
                for (int side = 0; side < 4; side++)
                {
                    TileCoord beside = FloorLiquidTiles.Beside(tile, side);
                    if (!seen.Contains(beside) && canSpread(tile, side))
                    {
                        seen.Add(beside);
                        covered.Add((beside, step + 1));
                    }
                }
            }

            return covered;
        }
    }
}
