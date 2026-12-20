#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using System;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Logging;
using SS3D.Permissions;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.PlayerControl;
using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// System used to spawn items. It also runs every item's per-frame work (<see cref="Item.Tick"/>) on each machine.
    /// </summary>
    public sealed class ItemSubSystem : NetworkSubSystem
    {
        private readonly List<Item> _ticking = new();

        private void Update()
        {
            // A copy: a tick can despawn or spawn items.
            SceneRegistry<Item>.CopyTo(_ticking);
            foreach (Item item in _ticking)
            {
                // An item an earlier one took away this frame.
                if (!item.Ticks)
                {
                    continue;
                }

                try
                {
                    item.Tick();
                }
                catch (Exception exception)
                {
                    // As if Unity had called it: one broken item must not stop the rest of the station's.
                    Debug.LogException(exception, item);
                }
            }

            _ticking.Clear();
        }

        /// <summary>
        /// Requests to spawn an item. Administrators only; server code calls <see cref="SpawnItem"/>.
        /// </summary>
        /// <param name="id">The item ID to spawn.</param>
        /// <param name="position">The desired position to spawn.</param>
        /// <param name="rotation">The desired rotation to apply.</param>
        [AuthorityCheck(AuthorityKind.Admin)]
        [ServerRpc(RequireOwnership = false)]
        public void CmdSpawnItem(string id, Vector3 position, Quaternion rotation, NetworkConnection conn = null)
        {
            if (!RpcInput.IsInStation(position) || !IsAdministrator(conn))
            {
                return;
            }

            SpawnItem(id, position, rotation);
        }

        private static bool IsAdministrator(NetworkConnection conn)
        {
            bool allowed = conn != null && SubSystems.TryGet(out PlayerSubSystem players)
                && SubSystems.TryGet(out PermissionSubSystem permissions)
                && permissions.IsAtLeast(players.GetCkey(conn), ServerRoleTypes.Administrator);
            if (!allowed)
            {
                Log.Warning(typeof(ItemSubSystem), "Refused an item spawn request from a non-admin connection {clientId}",
                    Logs.ServerOnly, conn?.ClientId ?? -1);
            }

            return allowed;
        }

        /// <summary>
        /// Spawns an Item lying at its rest pose (<see cref="ItemPlacement"/>), turned <paramref name="yawDegrees"/>.
        /// Use this for anything put down on the floor; <see cref="SpawnItem"/> takes a raw world rotation.
        /// </summary>
        [Server]
        public Item SpawnItemAtRest(string id, Vector3 position, float yawDegrees = 0f, bool isLogged = true)
        {
            Item itemPrefab = Assets.Get<Item>(AssetDatabases.Items, id);
            Quaternion rotation = itemPrefab != null
                ? ItemPlacement.WorldRotation(itemPrefab, yawDegrees)
                : Quaternion.Euler(0f, yawDegrees, 0f);
            return SpawnItem(id, position, rotation, isLogged);
        }

        /// <summary>
        /// Spawns an Item at a position and an exact world rotation. Identity means identity, not the rest pose:
        /// use <see cref="SpawnItemAtRest"/> to put an item down at rest.
        ///
        /// TODO: Create a ItemSpawnOptions struct.
        /// </summary>
        /// <param name="id">The item ID to spawn.</param>
        /// <param name="position">The desired position to spawn.</param>
        /// <param name="rotation">The world rotation to apply.</param>
        /// <param name="isLogged">False when the caller logs what it spawns itself, several items in one line: in a build too,
        /// a line takes as long as the spawn.</param>
        [Server]
        public Item SpawnItem(string id, Vector3 position, Quaternion rotation, bool isLogged = true)
        {
            Item itemPrefab = Assets.Get<Item>(AssetDatabases.Items, id);
            Item itemInstance = Instantiate(itemPrefab, position, rotation);
            ServerManager.Spawn(itemInstance.GameObject);

            // Loose in the world, it goes on the map so a reset takes it away; storing it takes it off again.
            ItemLifecycle.ServerTrack(itemInstance);

            if (isLogged)
            {
                Log.Information(this, "Item {itemInstance} spawned at {position}", Logs.ServerOnly, itemInstance.name, position);
            }

            return itemInstance;
        }


        /// <summary>
        /// Requests to spawn an item in a given container. Administrators only; server code calls
        /// <see cref="SpawnItemInContainer"/>.
        /// </summary>
        /// <param name="id">The item ID to spawn.</param>
        /// <param name="position">The desired position to spawn.</param>
        /// <param name="rotation">The desired rotation to apply.</param>
        [AuthorityCheck(AuthorityKind.Admin)]
        [ServerRpc(RequireOwnership = false)]
        public void CmdSpawnItemInContainer(Item id, AttachedContainer attachedContainer, NetworkConnection conn = null)
        {
            if (id == null || !IsAdministrator(conn))
            {
                return;
            }

            SpawnItemInContainer(id.Name, attachedContainer);
        }

        /// <summary>
        /// Spawns an Item inside a container.
        ///
        /// TODO: Create a ItemSpawnOptions struct.
        /// </summary>
        /// <param name="id">The item ID to spawn.</param>
        /// <param name="container">The container to spawn into.</param>
        [Server]
        public Item SpawnItemInContainer(string id, AttachedContainer attachedContainer)
        {
            Item itemPrefab = Assets.Get<Item>(AssetDatabases.Items, id);

            if (attachedContainer is not null && itemPrefab is not null)
            {
                return SpawnItemInContainer(itemPrefab.GameObject, attachedContainer);
            }

            Log.Error(this, "Container does not found!", Logs.ServerOnly);
            return null;

        }

        // <summary>
        /// Spawns an Item inside a container.
        ///
        /// TODO: Create a ItemSpawnOptions struct.
        /// </summary>
        /// <param name="id">The item ID to spawn.</param>
        /// <param name="container">The container to spawn into.</param>
        /// <param name="logSpawn">False for a caller that logs one line for a batch, such as a paper bin filling up.</param>
        /// <returns>The spawned item, or null when the container refused it (the item is despawned).</returns>
        [Server]
        public Item SpawnItemInContainer(GameObject item, AttachedContainer attachedContainer, bool logSpawn = true)
        {
            // At the container, not the world origin: a client that never hears of the container still has it nearby.
            Transform at = attachedContainer.transform;
            Item itemInstance = Instantiate(item, at.position, at.rotation).GetComponent<Item>();
            ServerManager.Spawn(itemInstance.GameObject);
            if (!attachedContainer.AddItem(itemInstance))
            {
                // Don't leave a refused item lying at the spawn point (the world origin).
                Log.Warning(this, "Item {item} does not fit in container {container}", Logs.ServerOnly, itemInstance.name, attachedContainer.ContainerName);
                ItemLifecycle.ServerDelete(itemInstance);
                return null;
            }

            if (logSpawn)
            {
                Log.Information(this, "Item {item} spawned in container {container}", Logs.ServerOnly, itemInstance.name, attachedContainer.ContainerName);
            }

            return itemInstance;
        }

        /// <summary>
        /// Return the item in the active hand of the given player entity.
        /// </summary>
        public Item GetItemInHand(Entity playerEntity)
        {
            Hands hands = playerEntity.GetComponentInParent<HumanInventory>().Hands;
            return hands.SelectedHand.ItemInHand;
        }


    }
}