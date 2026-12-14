using System.Collections.Generic;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Item-on-item assembly host (crafting.md §2a): the item's own catalog name is its graph node
    /// (<c>SteelRod</c>, <c>WiredRod</c>). Completing a step consumes the held input, deletes this item,
    /// and spawns the result in the same hand/container or at the same spot on the floor.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Item))]
    public sealed class ItemAssembly : MonoBehaviour, IInteractionTarget, IAssemblyHost
    {
        private static readonly List<AssemblyStepRule> StepsScratch = new(4);

        [Tooltip("Optional graph node override; when empty, uses this item's catalog name.")]
        [SerializeField] private string _nodeOverride = string.Empty;

        private Item _item;

        public string Node
        {
            get
            {
                if (!string.IsNullOrEmpty(_nodeOverride))
                {
                    return _nodeOverride;
                }

                if (_item == null)
                {
                    _item = GetComponent<Item>();
                }

                return AssemblyToolCheck.ResolveAssetName(_item);
            }
        }

        public string BoardAssetName => string.Empty;

        public bool Anchored => false;

        public bool PanelOpen => false;

        public Vector3 Position => transform.position;

        public Item HostItem => _item != null ? _item : (_item = GetComponent<Item>());

        private void Awake()
        {
            _item = GetComponent<Item>();
        }

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            AssemblyStepInteraction.CreateForHost(this, StepsScratch);

        public bool IsInHandsOf(IInteractionSource source) =>
            AssemblyToolCheck.IsItemInActorHands(source, HostItem);

        public int GetStoredCount(string assetName) => 0;

        public bool CanStore(string assetName, int count) => false;

        public bool TryStore(string assetName, int count, IAssemblyInput input) => false;

        public void Release(string assetName, int count)
        {
        }

        public void SetNode(string node, string boardAssetName)
        {
        }

        public bool TryDryRunReplace(string resultAssetName)
        {
            if (HostItem == null || string.IsNullOrEmpty(resultAssetName))
            {
                return false;
            }

            return SubSystems.TryGet(out TileSubSystem tiles)
                && SubSystems.TryGet(out ItemSubSystem _)
                && tiles.GetAsset(resultAssetName) is ItemObjectSo itemSo
                && itemSo.PrefabAsset != null;
        }

        public bool TryReplace(string resultAssetName)
        {
            Item current = HostItem;
            if (current == null || current.NetworkObject == null || !current.NetworkObject.IsSpawned
                || !current.IsServerInitialized || !TryDryRunReplace(resultAssetName))
            {
                return false;
            }

            if (!SubSystems.TryGet(out TileSubSystem tiles) || !SubSystems.TryGet(out ItemSubSystem items)
                || tiles.GetAsset(resultAssetName) is not ItemObjectSo itemSo || itemSo.PrefabAsset == null)
            {
                return false;
            }

            AttachedContainer previousContainer = current.Container;
            Vector2Int previousSlot = previousContainer != null ? previousContainer.PositionOf(current) : default;
            Vector3 worldPosition = current.transform.position;
            float yaw = current.transform.eulerAngles.y;

            current.Delete();

            if (previousContainer != null)
            {
                Item spawned = items.SpawnItem(itemSo.PrefabAsset.Id, previousContainer.transform.position, Quaternion.identity);
                if (spawned == null)
                {
                    return false;
                }

                bool stored = (previousSlot.x >= 0 && previousSlot.y >= 0 && previousContainer.AddItemPosition(spawned, previousSlot))
                    || previousContainer.AddItem(spawned);
                if (!stored)
                {
                    AssemblyItemSpawner.PlaceLooseAt(spawned, previousContainer.transform.position);
                }

                return true;
            }

            return AssemblyItemSpawner.SpawnDropped(resultAssetName, 1, worldPosition, yaw) != null;
        }

        public bool TryTeardown(AssemblyBoardRecipe board) => false;
    }
}
