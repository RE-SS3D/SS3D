using System.Collections.Generic;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Shuttles
{
    /// <summary>
    /// How a shuttle lies against the station: square, tile against tile, the hatch's edge on the dock's
    /// (Documents/design/shuttles.md §3).
    /// </summary>
    public static class DockFit
    {
        /// <summary>Within this much of its place (metres, degrees) a shuttle can be drawn in.</summary>
        public const float ReachMetres = 3f;
        public const float ReachDegrees = 20f;

        /// <summary>
        /// Where a grid stands with its <paramref name="hatch"/> against the station's <paramref name="dock"/>: whole tiles
        /// and quarter turns, exactly. Decks are level, at the station's height.
        /// </summary>
        public static GridFrame Pose(TileEdge hatch, TileEdge dock)
        {
            int yaw = TileHelper.GetRotationAngle(TileHelper.GetOpposite(dock.Outward)) - TileHelper.GetRotationAngle(hatch.Outward);
            Vector3 arm = Quaternion.Euler(0f, yaw, 0f) * new Vector3(hatch.Tile.Grid.x, 0f, hatch.Tile.Grid.y);
            TileCoord stands = dock.Beyond;
            return new GridFrame(new Vector3(stands.Grid.x - Mathf.RoundToInt(arm.x), 0f, stands.Grid.y - Mathf.RoundToInt(arm.z)), Mathf.Repeat(yaw, 360f));
        }

        public static bool InReach(in GridFrame from, in GridFrame pose) =>
            Vector3.Distance(from.Position, pose.Position) <= ReachMetres && Mathf.Abs(Mathf.DeltaAngle(from.Yaw, pose.Yaw)) <= ReachDegrees;

        /// <summary>
        /// The tiles in the way of <paramref name="shuttle"/> standing at <paramref name="pose"/>: whatever is built on the
        /// station there, and other shuttles' decks. People and loose things aren't in it.
        /// </summary>
        public static void FindBlockers(TileMapRegistry maps, TileMap shuttle, in GridFrame pose, List<TileCoord> into)
        {
            into.Clear();
            foreach (TileChunk chunk in shuttle.GetAllChunks())
            {
                for (int x = 0; x < TileChunk.ChunkSize; x++)
                {
                    for (int y = 0; y < TileChunk.ChunkSize; y++)
                    {
                        Vector3 tile = chunk.GetWorldPosition(x, y);
                        if (!TileMapRegistry.HasFloor(shuttle, tile))
                            continue;

                        Vector3 world = pose.PointToWorld(tile);
                        foreach (TileMap map in maps.All)
                        {
                            if (map == null || map == shuttle)
                                continue;

                            TileCoord there = TileCoord.At(map.Frame.ToMap(world), map.MapId);
                            if (IsBuiltOn(map, there))
                                into.Add(there);
                        }
                    }
                }
            }
        }

        private static bool IsBuiltOn(TileMap map, TileCoord tile)
        {
            if (!map.TryGetTileLocations(new Vector3(tile.Grid.x, 0f, tile.Grid.y), out ITileLocation[] layers))
                return false;

            foreach (ITileLocation layer in layers)
            {
                if (layer != null && !layer.IsFullyEmpty())
                    return true;
            }

            return false;
        }
    }
}
