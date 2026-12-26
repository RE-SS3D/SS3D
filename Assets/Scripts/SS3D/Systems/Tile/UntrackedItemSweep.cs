using System.Collections.Generic;
using SS3D.Core;
using SS3D.Logging;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// At a round's unload and before a station restore: destroys every item lying in the world that the map doesn't
    /// track (no <see cref="PlacedItemObject"/>, not in a container). A map item left so was released without
    /// <see cref="ItemLifecycle"/> and is warned about; one with no map asset (a gibbed body's limbs and organs) can't
    /// be tracked and goes quietly. One aboard a shuttle is the shuttle's, and stays with it.
    /// </summary>
    public static class UntrackedItemSweep
    {
        public static void Run(Object logSource)
        {
            // A copy: destroying an item unregisters it.
            var allItems = new List<Item>();
            SceneRegistry<Item>.CopyTo(allItems);

            foreach (Item item in allItems)
            {
                // Already destroyed: a loose container destroyed earlier in this loop takes its attached contents
                // with it. Touching one throws (NullReferenceException in a player build) and aborts the restore.
                if (item == null)
                {
                    continue;
                }

                // Skip items that are in containers (player inventory, etc.)
                // and items that already have PlacedItemObject (they're already tracked)
                if (item.Container != null || item.GetComponent<PlacedItemObject>() != null)
                {
                    continue;
                }

                if (!TileMaps.FrameHolding(item.transform).IsWorld)
                {
                    continue;
                }

                // Destroy items that are in the world but not tracked by TileMap
                if (item.gameObject != null)
                {
                    if (IsMapItem(item))
                    {
                        Log.Warning(logSource, "Destroying untracked item: {itemName} at position {position}",
                            Logs.Generic, item.gameObject.name, item.gameObject.transform.position);
                    }

                    Object.DestroyImmediate(item.gameObject);
                }
            }
        }

        // By id, which logs nothing: most items without a map asset are body parts.
        private static bool IsMapItem(Item item) =>
            item.Asset != null && SubSystems.TryGet(out TileSubSystem tiles) && tiles.GetAssetById(item.Asset.Id) is ItemObjectSo;
    }
}
