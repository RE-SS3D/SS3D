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
    /// System used to spawn items. It also runs the per-frame work of the items that have any
    /// (<see cref="Item.Work"/>) on each machine, and on the server looks after what loose items rest on.
    /// </summary>
    public sealed class ItemSubSystem : NetworkSubSystem
    {
        /// <summary>Each loose item's floor support is checked this often (s): items rest for long stretches.</summary>
        private const float SupportCheckInterval = 0.25f;

        /// <summary>Items with an interaction or a drag in progress. An item adds itself, and leaves once it has no more to do.</summary>
        private readonly List<Item> _working = new();

        private int _nextToCheck;
        private float _checksDue;

        /// <summary>The pictures of items whose icon follows their state.</summary>
        internal ItemStateIcons StateIcons { get; } = new();

        /// <summary>Calls <see cref="Item.Work"/> on <paramref name="item"/> every frame until it is done.</summary>
        internal void StartWork(Item item)
        {
            if (!_working.Contains(item))
            {
                _working.Add(item);
            }
        }

        private void Update()
        {
            // Backwards by index: a step can start work on another item, or despawn this one.
            for (int i = _working.Count - 1; i >= 0; i--)
            {
                Item item = _working[i];
                // One turned off keeps its place, and goes on when it is turned on again.
                if (item == null || (item.IsLive && !Work(item)))
                {
                    _working.RemoveAt(i);
                }
            }

            if (IsServerInitialized)
            {
                ServerCheckSupport(Time.deltaTime);
            }
        }

        private static bool Work(Item item)
        {
            try
            {
                return item.Work();
            }
            catch (Exception exception)
            {
                // As if Unity had called it: one broken item must not stop the rest of the station's.
                Debug.LogException(exception, item);
                return true;
            }
        }

        // A few items each frame, so that all of them have had their turn once in the interval.
        private void ServerCheckSupport(float seconds)
        {
            IReadOnlyList<Item> items = SceneRegistry<Item>.All;
            _checksDue = Mathf.Min(_checksDue + (items.Count * seconds / SupportCheckInterval), items.Count);
            for (; _checksDue >= 1f && items.Count > 0; _checksDue--)
            {
                _nextToCheck = _nextToCheck + 1 < items.Count ? _nextToCheck + 1 : 0;
                try
                {
                    items[_nextToCheck].ServerCheckSupport();
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception, this);
                }
            }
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
        public Item SpawnItemAtRest(string id, Vector3 position, float yawDegrees = 0f, bool isLogged = true)
        {
            if (this.RefuseOnClient()) return null;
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
        public Item SpawnItem(string id, Vector3 position, Quaternion rotation, bool isLogged = true)
        {
            if (this.RefuseOnClient()) return null;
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
        public Item SpawnItemInContainer(string id, AttachedContainer attachedContainer)
        {
            if (this.RefuseOnClient()) return null;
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
        public Item SpawnItemInContainer(GameObject item, AttachedContainer attachedContainer, bool logSpawn = true)
        {
            if (this.RefuseOnClient()) return null;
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