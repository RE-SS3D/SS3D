using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Server helpers for spawning, merging, and dropping assembly items cleanly onto the floor
    /// or into hands/containers (lifted with <see cref="ItemUtility.Place"/> and put on the map through
    /// <see cref="ItemLifecycle"/>).
    /// </summary>
    public static class AssemblyItemSpawner
    {
        private const float DropLift = 0.15f;

        /// <summary>
        /// Server: spawns <paramref name="count"/> units of <paramref name="assetName"/> at rest on the floor, splitting across stack limits.
        /// Pass <paramref name="snapToSurface"/> = false and <paramref name="isLogged"/> = false for bulk blast salvage to avoid
        /// per-item <see cref="Physics.SyncTransforms"/> calls, duplicate map tracking, and log spam.
        /// </summary>
        public static Item SpawnDropped(string assetName, int count, Vector3 worldPosition, float yawDegrees = 0f,
            bool isLogged = true, bool snapToSurface = true)
        {
            if (string.IsNullOrEmpty(assetName) || count <= 0)
            {
                return null;
            }

            if (!TryResolveItemSo(assetName, out _, out ItemSubSystem items, out ItemObjectSo itemSo))
            {
                return null;
            }

            Item first = null;
            int remaining = count;
            Vector3 drop = worldPosition + Vector3.up * DropLift;
            while (remaining > 0)
            {
                Item spawned = items.SpawnItemAtRest(itemSo.PrefabAsset.Id, drop, yawDegrees, isLogged);
                if (spawned == null)
                {
                    break;
                }

                if (first == null)
                {
                    first = spawned;
                }
                int batch = spawned.IsStackable ? Math.Min(remaining, Math.Max(1, spawned.MaxStackSize)) : 1;
                if (spawned.IsStackable)
                {
                    spawned.SetStackCount(batch);
                }

                if (snapToSurface)
                {
                    PlaceOnFloor(spawned, drop);
                }

                remaining -= batch;
            }

            return first;
        }

        /// <summary>Server: spawns <paramref name="count"/> units of <paramref name="assetName"/> straight into <paramref name="container"/>.</summary>
        public static bool TrySpawnIntoContainer(string assetName, int count, AttachedContainer container)
        {
            if (container == null || string.IsNullOrEmpty(assetName) || count <= 0)
            {
                return false;
            }

            if (!TryResolveItemSo(assetName, out _, out ItemSubSystem items, out ItemObjectSo itemSo))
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
                spawned.SetStackCount(Math.Min(count, Math.Max(1, spawned.MaxStackSize)));
            }

            if (container.AddItem(spawned))
            {
                return true;
            }

            spawned.Delete();
            return false;
        }

        /// <summary>
        /// Server: delivers <paramref name="count"/> units of <paramref name="assetName"/>, merging into compatible
        /// existing stacks in <paramref name="preferredContainer"/> or <paramref name="actorHand"/>'s hands first,
        /// then placing new stack(s) into <paramref name="preferredContainer"/> / free hand / floor, respecting
        /// <see cref="Item.MaxStackSize"/>.
        /// </summary>
        public static bool DeliverStack(
            string assetName,
            int count,
            Hand actorHand,
            Vector3 worldPosition,
            AttachedContainer preferredContainer = null,
            Vector2Int? preferredSlot = null,
            float yawDegrees = 0f)
        {
            if (string.IsNullOrEmpty(assetName) || count <= 0)
            {
                return false;
            }

            if (!TryResolveItemSo(assetName, out _, out ItemSubSystem items, out ItemObjectSo itemSo))
            {
                return false;
            }

            int remaining = count;
            Hands hands = actorHand != null ? actorHand.GetComponentInParent<Hands>() : null;

            // 1. Merge into compatible existing stacks in preferred container and actor's hands.
            if (preferredContainer != null)
            {
                remaining = MergeIntoContainer(preferredContainer, assetName, remaining);
            }

            if (remaining > 0 && hands != null)
            {
                foreach (Hand candidate in hands.PlayerHands)
                {
                    if (candidate != null && candidate.Container != null && candidate.Container != preferredContainer)
                    {
                        remaining = MergeIntoContainer(candidate.Container, assetName, remaining);
                        if (remaining <= 0)
                        {
                            break;
                        }
                    }
                }
            }

            if (remaining <= 0)
            {
                return true;
            }

            // 2. Spawn remaining units in MaxStackSize batches into preferred container, free hand, or floor.
            Vector3 drop = worldPosition + Vector3.up * 0.2f;
            bool spawnedAny = false;
            while (remaining > 0)
            {
                Item spawned = items.SpawnItemAtRest(itemSo.PrefabAsset.Id, drop, yawDegrees);
                if (spawned == null)
                {
                    break;
                }

                spawnedAny = true;
                int batch = spawned.IsStackable ? Math.Min(remaining, Math.Max(1, spawned.MaxStackSize)) : 1;
                if (spawned.IsStackable)
                {
                    spawned.SetStackCount(batch);
                }

                remaining -= batch;

                if (TryPlaceInContainer(spawned, preferredContainer, preferredSlot))
                {
                    preferredSlot = null;
                    continue;
                }

                if (TryPlaceInHands(spawned, hands, preferredContainer))
                {
                    continue;
                }

                PlaceOnFloor(spawned, drop);
            }

            return spawnedAny || remaining < count;
        }

        /// <summary>
        /// Server: hands <paramref name="count"/> units of <paramref name="assetName"/> into a free or matching
        /// hand of <paramref name="actorHand"/>'s body, falling back to placing them loose at <paramref name="worldPosition"/>.
        /// </summary>
        public static void GiveOrDrop(string assetName, int count, Hand actorHand, Vector3 worldPosition) =>
            DeliverStack(assetName, count, actorHand, worldPosition);

        /// <summary>
        /// Server: hands an already-spawned <paramref name="item"/> into a free hand of <paramref name="actorHand"/>'s body,
        /// falling back to leaving it loose at <paramref name="worldPosition"/> (/tg/ <c>put_in_hands</c>, else the floor).
        /// For an item that carries state of its own, which a spawn by asset name can't set.
        /// </summary>
        public static void GiveOrDrop(Item item, Hand actorHand, Vector3 worldPosition)
        {
            if (item == null)
            {
                return;
            }

            Hands hands = actorHand != null ? actorHand.GetComponentInParent<Hands>() : null;
            if (!TryPlaceInHands(item, hands, null))
            {
                PlaceOnFloor(item, worldPosition + (Vector3.up * DropLift));
            }
        }

        /// <summary>
        /// Server: lets an already-spawned item go at rest on the floor, out of any container it is in, and puts it on the map.
        /// </summary>
        public static void PlaceLooseAt(Item item, Vector3 worldPosition)
        {
            if (item == null)
            {
                return;
            }

            Vector3 drop = worldPosition + Vector3.up * DropLift;
            Quaternion rest = ItemPlacement.WorldRotation(item, 0f);
            ItemLifecycle.ServerReleaseToWorld(item, drop, rest, onSurface: true, ignoreConditions: true);
        }

        private static int MergeIntoContainer(AttachedContainer container, string assetName, int remaining)
        {
            if (container == null || remaining <= 0)
            {
                return remaining;
            }

            foreach (Item existing in container.Items)
            {
                if (existing == null || !existing.IsStackable
                    || !string.Equals(AssemblyToolCheck.ResolveAssetName(existing), assetName, StringComparison.Ordinal))
                {
                    continue;
                }

                int space = existing.MaxStackSize - existing.StackCount;
                if (space <= 0)
                {
                    continue;
                }

                int add = Math.Min(remaining, space);
                existing.SetStackCount(existing.StackCount + add);
                remaining -= add;
                if (remaining <= 0)
                {
                    break;
                }
            }

            return remaining;
        }

        private static bool TryPlaceInContainer(Item item, AttachedContainer container, Vector2Int? preferredSlot)
        {
            if (container == null || !container.CanContainItem(item))
            {
                return false;
            }

            if (preferredSlot.HasValue && preferredSlot.Value.x >= 0 && preferredSlot.Value.y >= 0
                && container.AddItemPosition(item, preferredSlot.Value))
            {
                return true;
            }

            return container.AddItem(item);
        }

        private static bool TryPlaceInHands(Item item, Hands hands, AttachedContainer skipContainer)
        {
            if (hands == null)
            {
                return false;
            }

            foreach (Hand candidate in hands.PlayerHands)
            {
                if (candidate != null && candidate.Container != null && candidate.Container != skipContainer
                    && candidate.Container.CanContainItem(item) && candidate.Container.AddItem(item))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool TryResolveItemSo(string assetName, out TileSubSystem tiles, out ItemSubSystem items, out ItemObjectSo itemSo)
        {
            tiles = null;
            items = null;
            itemSo = null;
            return SubSystems.TryGet(out tiles)
                && SubSystems.TryGet(out items)
                && tiles.GetAsset(assetName) is ItemObjectSo resolved
                && resolved.PrefabAsset != null
                && (itemSo = resolved) != null;
        }

        private static void PlaceOnFloor(Item item, Vector3 drop)
        {
            ItemLifecycle.ServerReleaseToWorld(item, drop, item.transform.rotation, onSurface: true);
        }
    }
}
