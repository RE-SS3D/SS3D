using System.Collections.Generic;
using System.Linq;
using SS3D.Core;
using SS3D.Logging;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Writes what is off the map (a carried machine, one left hanging over space, a crate on a MULEbot) into a map save without moving them:
    /// each goes on the tile it would fall to, else on the one it was lifted from. A save changes nothing in the round, so a
    /// bug report with the map attached leaves every carrier holding their machine.
    /// </summary>
    public static class LiftedMachineSave
    {
        /// <summary>Server: adds every lifted machine on <paramref name="map"/> to <paramref name="saved"/>.</summary>
        public static void AppendTo(TileMap map, SavedTileMap saved)
        {
            if (map == null || saved?.savedChunkList == null)
            {
                return;
            }

            List<ILiftedLoad> all = new();
            SceneRegistry<ILiftedLoad>.CopyTo(all);
            HashSet<Vector2Int> taken = new();
            foreach (ILiftedLoad load in all)
            {
                PlacedTileObject placed = load.Lifted;
                if (placed == null || TileMaps.TileUnder(load.LiftedFrom).MapId != map.MapId)
                {
                    continue;
                }

                Direction facing = load.LiftedFacing;
                if (!TryPickCell(map, load, placed, facing, taken, out Vector2Int cell)
                    || !TryAdd(map, saved, placed, cell, facing))
                {
                    Log.Warning(typeof(LiftedMachineSave), "{machine} is off the map with no tile to save it on; the save leaves it out",
                        Logs.Important, placed.name);
                    continue;
                }

                taken.Add(cell);
            }
        }

        private static bool TryPickCell(TileMap map, ILiftedLoad load, PlacedTileObject placed, Direction facing,
            HashSet<Vector2Int> taken, out Vector2Int cell)
        {
            if (CarryRules.TryFindNear(map, placed, load.LiftedFrom, facing, out cell) && !taken.Contains(cell))
            {
                return true;
            }

            cell = placed.WorldOrigin;
            return !taken.Contains(cell) && TileRelocation.CanStandOn(map, placed, cell);
        }

        private static bool TryAdd(TileMap map, SavedTileMap saved, PlacedTileObject placed, Vector2Int cell, Direction facing)
        {
            Vector2Int key = map.GetKey(new Vector3(cell.x, 0f, cell.y));
            SavedTileChunk chunk = saved.savedChunkList.FirstOrDefault(each => each != null && each.chunkKey == key);
            if (chunk == null)
            {
                return false;
            }

            Vector2Int local = new(cell.x - Mathf.RoundToInt(chunk.originPosition.x), cell.y - Mathf.RoundToInt(chunk.originPosition.z));
            SavedPlacedTileObject entry = placed.Save();
            entry.origin = local;
            entry.dir = facing;
            entry.yaw = 0f;
            List<ISavedTileLocation> tiles = new(chunk.savedTiles ?? System.Array.Empty<ISavedTileLocation>())
            {
                new SavedTileSingleLocation(entry, local, placed.Layer),
            };
            chunk.savedTiles = tiles.ToArray();
            return true;
        }
    }
}
