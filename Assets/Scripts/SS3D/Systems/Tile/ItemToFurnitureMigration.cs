using System;
using SS3D.Logging;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// A map saved before something became furniture still lists it as a loose item: the supply crate, before schema 5.
    /// It is placed on the tile it lay on, or one next to it, with its saved contents; saving the map keeps it.
    /// </summary>
    public static class ItemToFurnitureMigration
    {
        /// <summary>Places <paramref name="saved"/> if its asset is a tile object now; reports it as skipped otherwise.</summary>
        public static bool TryPlace(TileMap map, TileSubSystem tiles, SavedPlacedItemObject saved, Action<string> reportSkipped)
        {
            if (tiles.GetSavedAsset(saved.id, saved.itemName) is not TileObjectSo tile)
            {
                Log.Warning(map, "Skipping unknown or removed item asset '{assetName}' while loading map",
                    Logs.Generic, saved.itemName);
                reportSkipped(saved.itemName);
                return false;
            }

            Direction dir = FreeTile.Facing(saved.rotation.eulerAngles.y, out float yaw);
            if (!FreeTile.TryFindNear(map, tile, saved.worldPosition, dir, out Vector3 cell))
            {
                Log.Warning(map, "Skipping '{assetName}' at {position} while loading map: no free tile for it",
                    Logs.Generic, saved.itemName, saved.worldPosition);
                reportSkipped(saved.itemName + " (no free tile)");
                return false;
            }

            return map.PlaceTileObject(tile, cell, dir, true, false, true, saved.setup, reportSkipped, yaw, out _);
        }
    }
}
