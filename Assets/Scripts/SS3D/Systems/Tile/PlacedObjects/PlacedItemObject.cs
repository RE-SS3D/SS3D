using Coimbra;
using FishNet;
using FishNet.Object;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.Persistence;
using SS3D.Logging;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile.TileMapCreator;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Component which is added to every item that is part of the tilemap.
    /// </summary>
    public class PlacedItemObject : NetworkBehaviour
    {
        /// <summary>
        ///  Places an item on the tilemap at a given position and exact world rotation. Callers placing a fresh item
        ///  at rest compose yaw with <see cref="SS3D.Systems.Inventory.Items.ItemPlacement"/>; a map load passes the
        ///  saved world rotation back unchanged.
        /// </summary>
        /// <param name="worldPosition"></param>
        /// <param name="origin"></param>
        /// <param name="rotation"></param>
        /// <param name="itemSo"></param>
        /// <param name="existingItem">The existing Item GameObject to add the PlacedItemObject component to</param>
        /// <returns></returns>
        public static PlacedItemObject Create(Vector3 worldPosition, Quaternion rotation, ItemObjectSo itemSo, GameObject existingItem = null) =>
            Create(worldPosition, rotation, itemSo, existingItem, null, null);

        /// <summary>
        /// As <see cref="Create(Vector3, Quaternion, ItemObjectSo, GameObject)"/>, then applies the saved
        /// <paramref name="setup"/> right after the spawn, over the defaults <c>OnStartServer</c> set.
        /// </summary>
        public static PlacedItemObject Create(Vector3 worldPosition, Quaternion rotation, ItemObjectSo itemSo, GameObject existingItem,
            IReadOnlyList<SavedSetupEntry> setup, Action<string> reportSkipped, MapFrame frame = default)
        {
            GameObject placedGameObject;
            
            if (existingItem != null)
            {
                // Use the existing item GameObject (drop/place callers pass its resulting pose).
                placedGameObject = existingItem;
            }
            else
            {
                GameObject itemPrefab = Assets.Get<GameObject>(itemSo.PrefabAsset);
                placedGameObject = Instantiate(itemPrefab);

#if UNITY_SERVER
                ServerVisualsUtility.DisableRenderingComponents(placedGameObject);
#endif
            }

            ItemUtility.SetWorldPose(placedGameObject.transform, frame.ToWorld(worldPosition), frame.ToWorld(rotation));

            PlacedItemObject placedObject = placedGameObject.GetComponent<PlacedItemObject>();
            if (placedObject == null)
            {
                // Ideally an editor script adds this instead of doing it at runtime
                placedObject = placedGameObject.AddComponent<PlacedItemObject>();
            }

            placedObject.Setup(worldPosition, rotation, itemSo);

            NetworkObject networkObject = placedObject.GetComponent<NetworkObject>();
            if (InstanceFinder.ServerManager != null && networkObject != null)
            {
                if (!networkObject.IsSpawned)
                {
                    InstanceFinder.ServerManager.Spawn(placedGameObject);
                }

                // Aboard at once, as an item dropped there. It spawns in the world first: that is where clients keep it as it goes aboard.
                if (!frame.IsWorld && placedGameObject.TryGetComponent(out Item item) && placedGameObject.TryGetComponent(out Rigidbody body))
                    GridCargo.ServerFollow(item, body);
            }
            else if (networkObject == null)
            {
                Log.Warning(SubSystems.Get<TileSubSystem>(), "{placedObject} does not have a Network Component and will not be spawned",
                    Logs.Generic, placedObject.NameString);
            }

            if (InstanceFinder.ServerManager == null)
                frame.Adopt(placedGameObject.transform);

            if (setup != null && setup.Count > 0)
                ObjectSetup.Restore(placedGameObject, setup, itemSo.NameString, reportSkipped);

            return placedObject;
        }

        private ItemObjectSo _itemSo;
        private Vector3 _worldPosition;
        private Quaternion _rotation;

        public string NameString => _itemSo.NameString;

        /// <summary>
        /// The map tracking this item, set by <see cref="TileMap.PlaceItemObject"/>. Unity's OnDestroy
        /// is used rather than a FishNet stop callback because this component is added at runtime and
        /// is not registered with the NetworkObject.
        /// </summary>
        internal TileMap Owner { get; set; }

        /// <summary>
        /// Set up a new item object.
        /// </summary>
        /// <param name="worldPosition"></param>
        /// <param name="rotation"></param>
        /// <param name="itemSo"></param>
        public void Setup(Vector3 worldPosition, Quaternion rotation, ItemObjectSo itemSo)
        {
            _worldPosition = worldPosition;
            _rotation = rotation;
            _itemSo = itemSo;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            TileLayerVisibilityService.TryApplyPlacedItem(this);
        }

        private void OnDestroy()
        {
            if (Owner != null)
                Owner.ForgetDestroyedItem(this);
        }

        /// <summary>
        /// Updates the position and rotation of this placed item object, in its map's coordinates.
        /// </summary>
        /// <param name="worldPosition"></param>
        /// <param name="rotation"></param>
        public void UpdatePosition(Vector3 worldPosition, Quaternion rotation)
        {
            _worldPosition = worldPosition;
            _rotation = rotation;
            MapFrame frame = Owner != null ? Owner.Frame : default;
            ItemUtility.SetWorldPose(transform, frame.ToWorld(worldPosition), frame.ToWorld(rotation));
        }

        /// <summary>
        /// Destroys itself.
        /// </summary>
        public void DestroySelf()
        {
            // Pure clients hit this during teardown after StopConnection; ServerManager.Despawn
            // then spam-logs "Cannot despawn object because server nor client are active."
            if (InstanceFinder.ServerManager == null || !InstanceFinder.IsServerStarted)
            {
                gameObject.Dispose(true);
                return;
            }

            if (TryGetComponent(out Item item))
            {
                ItemLifecycle.ServerDelete(item);
                return;
            }

            InstanceFinder.ServerManager.Despawn(gameObject);
        }

        /// <summary>
        /// Returns a new SaveObject for use in saving/loading.
        /// </summary>
        /// <returns></returns>
        public SavedPlacedItemObject Save()
        {
            return new SavedPlacedItemObject
            {
                id = SavedAssetLookup.IdOf(_itemSo),
                itemName = _itemSo.NameString,
                worldPosition = _worldPosition,
                rotation = _rotation,
                setup = ObjectSetup.Capture(gameObject),
            };
        }
    }
}