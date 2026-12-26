#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Attributes;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Wall mounts spawned on this client. The field of view shows or hides each one with the floor tile it
    /// faces (fov.md §4, systems/fov.md People, items, wall mounts). Main thread only.
    /// </summary>
    public static class ClientWallMounts
    {
        private static readonly List<PlacedTileObject> Members = new();

        public static IReadOnlyList<PlacedTileObject> All => Members;

        public static bool IsWallMount(PlacedTileObject placed) =>
            placed != null && placed.tileObjectSO != null
            && placed.tileObjectSO.layer is TileLayer.WallMountHigh or TileLayer.WallMountLow;

        /// <summary>World centre of the floor tile in front of the mount: the spot you'd stand on to use it.</summary>
        public static Vector3 FacingFloor(PlacedTileObject mount)
        {
            System.Tuple<int, int> step = TileHelper.ToCardinalVector(mount.Direction);
            Vector2Int floor = mount.WorldOrigin + new Vector2Int(step.Item1, step.Item2);
            return TileMaps.CentreOf(new TileCoord(mount.MapId, floor), mount.transform.position.y);
        }

        internal static void Add(PlacedTileObject mount)
        {
            if (!Members.Contains(mount))
                Members.Add(mount);
        }

        internal static void Remove(PlacedTileObject mount) => Members.Remove(mount);

        [SessionReset(StateScope.Round)]
        private static int ResetStatics()
        {
            int found = Members.Count;
            Members.Clear();
            return found;
        }
    }
}
