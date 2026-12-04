using SS3D.Systems.Tile.GasMarkers;
using SS3D.Systems.Tile.SpawnPoints;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Commands
{
    /// <summary>
    /// The spawn points and gas markers standing on a set of grid cells, and how to take them off and put them back:
    /// <see cref="MoveCellsCommand"/> carries them along with the cells they stand on.
    /// </summary>
    internal static class CellMarkers
    {
        public static List<SpawnPointRecord> SpawnPointsIn(MapEditorCommandContext ctx, HashSet<Vector2Int> cells)
        {
            List<SpawnPointRecord> found = new();
            if (ctx.SpawnPoints == null)
                return found;

            foreach (SpawnPointRecord record in ctx.SpawnPoints.Records)
            {
                if (cells.Contains(SpawnPointRegistry.TileKey(record.Position)))
                    found.Add(record);
            }

            return found;
        }

        public static List<GasMarkerRecord> GasMarkersIn(MapEditorCommandContext ctx, HashSet<Vector2Int> cells)
        {
            List<GasMarkerRecord> found = new();
            if (ctx.GasMarkers == null)
                return found;

            foreach (GasMarkerRecord record in ctx.GasMarkers.Records)
            {
                if (cells.Contains(SpawnPointRegistry.TileKey(record.Position)))
                    found.Add(record);
            }

            return found;
        }

        /// <summary>Takes these records off the map.</summary>
        public static void Remove(MapEditorCommandContext ctx, List<SpawnPointRecord> spawnPoints, List<GasMarkerRecord> gasMarkers)
        {
            foreach (SpawnPointRecord record in spawnPoints)
                ctx.SpawnPoints.TryClearAt(record.Position, out _);

            foreach (GasMarkerRecord record in gasMarkers)
                ctx.GasMarkers.TryClearAt(record.Position, out _);
        }

        /// <summary>Puts these records on the map, each <paramref name="shift"/> away from where it was recorded.</summary>
        public static void Place(MapEditorCommandContext ctx, List<SpawnPointRecord> spawnPoints, List<GasMarkerRecord> gasMarkers, Vector3 shift)
        {
            foreach (SpawnPointRecord record in spawnPoints)
            {
                SpawnPointRecord moved = record;
                moved.Position += shift;
                ctx.SpawnPoints.TryPlace(moved);
            }

            foreach (GasMarkerRecord record in gasMarkers)
            {
                GasMarkerRecord moved = record;
                moved.Position += shift;
                ctx.GasMarkers.TryPlace(moved);
            }
        }
    }
}
