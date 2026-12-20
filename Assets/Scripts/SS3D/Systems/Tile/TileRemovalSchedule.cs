#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Attributes;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Placed objects already destroyed and waiting to come off the map (a blast's demolition queue,
    /// <c>StructuralDamageService</c>). Work done for their sake is wasted, since they go a few frames later: a removal
    /// does not redraw a doomed neighbour's joins, and underfloor visibility does not reveal what stands on a doomed
    /// plenum, which takes it along. On a 600-yield blast on Firststation that was 78% of the joins redrawn and most of
    /// the underfloor reveals (a FishNet spawn to the host each).
    /// </summary>
    public static class TileRemovalSchedule
    {
        private static readonly HashSet<PlacedTileObject> Doomed = new();

        public static int Count => Doomed.Count;

        public static void Add(PlacedTileObject placed)
        {
            if (placed != null)
                Doomed.Add(placed);
        }

        public static void Remove(PlacedTileObject placed)
        {
            if (placed is not null)
                Doomed.Remove(placed);
        }

        public static void Clear() => Doomed.Clear();

        public static bool Contains(PlacedTileObject placed) => Doomed.Count > 0 && placed is not null && Doomed.Contains(placed);

        [SessionReset(StateScope.Round)]
        private static int ResetForNewSession()
        {
            int found = Doomed.Count;
            Doomed.Clear();
            return found;
        }
    }
}
