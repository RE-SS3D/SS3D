using SS3D.Core;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Server helpers for spawning and dropping assembly items cleanly onto the floor
    /// (lifted with <see cref="ItemUtility.Place"/> and registered via <see cref="IConstructionService.TryPlaceItem"/>).
    /// </summary>
    public static class AssemblyItemSpawner
    {
        private const float DropLift = 0.15f;

        /// <summary>Server: spawns <paramref name="count"/> units of <paramref name="assetName"/> at rest on the floor.</summary>
        public static Item SpawnDropped(string assetName, int count, Vector3 worldPosition, float yawDegrees = 0f)
        {
            if (string.IsNullOrEmpty(assetName) || count <= 0)
            {
                return null;
            }

            if (!SubSystems.TryGet(out TileSubSystem tiles) || !SubSystems.TryGet(out ItemSubSystem items)
                || tiles.GetAsset(assetName) is not ItemObjectSo itemSo || itemSo.PrefabAsset == null)
            {
                return null;
            }

            Vector3 drop = worldPosition + Vector3.up * DropLift;
            Item spawned = items.SpawnItemAtRest(itemSo.PrefabAsset.Id, drop, yawDegrees);
            if (spawned == null)
            {
                return null;
            }

            if (spawned.IsStackable)
            {
                spawned.SetStackCount(count);
            }

            PlaceOnFloor(spawned, itemSo, drop, tiles);
            return spawned;
        }

        /// <summary>Server: spawns <paramref name="count"/> units of <paramref name="assetName"/> straight into <paramref name="container"/>.</summary>
        public static bool TrySpawnIntoContainer(string assetName, int count, AttachedContainer container)
        {
            if (container == null || string.IsNullOrEmpty(assetName) || count <= 0)
            {
                return false;
            }

            if (!SubSystems.TryGet(out TileSubSystem tiles) || !SubSystems.TryGet(out ItemSubSystem items)
                || tiles.GetAsset(assetName) is not ItemObjectSo itemSo || itemSo.PrefabAsset == null)
            {
                return false;
            }

            Item spawned = items.SpawnItem(itemSo.PrefabAsset.Id, container.transform.position, Quaternion.identity, isLogged: false);
            if (spawned == null)
            {
                return false;
            }

            if (spawned.IsStackable)
            {
                spawned.SetStackCount(count);
            }

            if (container.AddItem(spawned))
            {
                return true;
            }

            spawned.Delete();
            return false;
        }

        /// <summary>
        /// Server: hands <paramref name="count"/> units of <paramref name="assetName"/> into a free or matching
        /// hand of <paramref name="actorHand"/>'s body, falling back to placing them loose at <paramref name="worldPosition"/>.
        /// </summary>
        public static void GiveOrDrop(string assetName, int count, Hand actorHand, Vector3 worldPosition)
        {
            if (string.IsNullOrEmpty(assetName) || count <= 0)
            {
                return;
            }

            if (!SubSystems.TryGet(out TileSubSystem tiles) || !SubSystems.TryGet(out ItemSubSystem items)
                || tiles.GetAsset(assetName) is not ItemObjectSo itemSo || itemSo.PrefabAsset == null)
            {
                return;
            }

            Vector3 drop = worldPosition + Vector3.up * 0.2f;
            Item spawned = items.SpawnItemAtRest(itemSo.PrefabAsset.Id, drop);
            if (spawned == null)
            {
                return;
            }

            if (spawned.IsStackable)
            {
                spawned.SetStackCount(count);
            }

            Hands hands = actorHand != null ? actorHand.GetComponentInParent<Hands>() : null;
            if (hands != null)
            {
                foreach (Hand candidate in hands.PlayerHands)
                {
                    if (candidate != null && candidate.Container != null
                        && candidate.Container.CanContainItem(spawned) && candidate.Container.AddItem(spawned))
                    {
                        return;
                    }
                }
            }

            PlaceOnFloor(spawned, itemSo, drop, tiles);
        }

        /// <summary>Server: places an already-spawned loose item cleanly at rest on the floor and tracks it on the tilemap.</summary>
        public static void PlaceLooseAt(Item item, Vector3 worldPosition)
        {
            if (item == null)
            {
                return;
            }

            Vector3 drop = worldPosition + Vector3.up * DropLift;
            Quaternion rest = ItemPlacement.WorldRotation(item, 0f);
            ItemUtility.Place(item, drop, rest);

            if (SubSystems.TryGet(out TileSubSystem tiles) && tiles.Construction != null
                && item.Asset != null && tiles.GetAsset(item.Asset) is ItemObjectSo itemSo)
            {
                tiles.Construction.TryPlaceItem(itemSo, item.transform.position, item.transform.rotation, item.gameObject);
            }
        }

        private static void PlaceOnFloor(Item item, ItemObjectSo itemSo, Vector3 drop, TileSubSystem tiles)
        {
            ItemUtility.Place(item, drop, item.transform.rotation);
            if (tiles.Construction != null)
            {
                tiles.Construction.TryPlaceItem(itemSo, item.transform.position, item.transform.rotation, item.gameObject);
            }
        }
    }
}
