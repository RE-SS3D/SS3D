using SS3D.Core;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary>Server: sheets coming out of a machine, in as many stacks as they need, riding the belt under them or left to fall.</summary>
    internal static class MachineSheets
    {
        public static void Drop(string asset, int count, Vector3 at, float yaw)
        {
            if (!SubSystems.TryGet(out TileSubSystem tiles) || !SubSystems.TryGet(out ItemSubSystem items)
                || tiles.GetAsset(asset) is not ItemObjectSo sheet || sheet.PrefabAsset == null)
            {
                return;
            }

            while (count > 0)
            {
                Item stack = items.SpawnItemAtRest(sheet.PrefabAsset.Id, at, yaw, isLogged: false);
                if (stack == null)
                {
                    return;
                }

                int batch = Mathf.Clamp(count, 1, Mathf.Max(1, stack.MaxStackSize));
                stack.SetStackCount(batch);
                count -= batch;
                if (ConveyorBelt.TryGetAt(at, TileMaps.TileOf(stack.transform).MapId, out IItemCarrier _))
                {
                    BeltRide.ServerBegin(stack);
                }
            }
        }
    }
}
