using System;
using SS3D.Core;
using SS3D.Systems.Furniture;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Bots
{
    /// <summary>Who works a MULEbot, and which doors it opens (/tg/ <c>req_one_access</c>, <c>additional_access</c>).</summary>
    public static class MuleAccess
    {
        /// <summary>A Cargo Technician's doors.</summary>
        public static readonly AccessMask Doors = AccessMask.FromLevels(AccessLevel.Cargo, AccessLevel.Maintenance, AccessLevel.Crew);

        /// <summary>Any one of these works locked controls, on the bot or from afar.</summary>
        public static readonly AccessMask Controls = AccessMask.FromLevels(AccessLevel.Cargo, AccessLevel.Science);

        /// <summary>For paths: whether it can open the shut door on a tile. One delegate for all, as a grid is kept for each.</summary>
        public static readonly Func<Vector2Int, bool> OpensDoor = CanOpenDoor;

        /// <summary>Server: whether the ID <paramref name="inventory"/> carries works a locked MULEbot.</summary>
        public static bool WorksControls(HumanInventory inventory) =>
            inventory != null && SubSystems.TryGet(out IdAccessSubSystem idAccess)
            && idAccess.CheckAccess(inventory, Controls, null, needsAll: false).Passed;

        private static bool CanOpenDoor(Vector2Int tile) =>
            SubSystems.TryGet(out TileSubSystem tiles) && tiles.CurrentMap != null
            && AirLockPassers.CanPass(new TileCoord(tiles.CurrentMap.MapId, tile), Doors);
    }
}
