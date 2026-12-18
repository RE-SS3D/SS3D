using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Item-on-item and stack-conversion assembly host (crafting.md §2a): the item's own catalog name is its
    /// graph node (<c>SteelSheet</c>, <c>SteelRod</c>, <c>WiredRod</c>, <c>GlassSheet</c>, <c>WoodLog</c>,
    /// <c>WoodPlank</c>). Supports both full replacement (<see cref="TryReplace"/>) and stack-aware partial
    /// consumption with multi-output merging and overflow delivery (<see cref="TryCraftStack"/>).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Item))]
    public sealed class ItemAssembly : MonoBehaviour, IInteractionTarget, IAssemblyHost
    {
        private static readonly List<AssemblyStepRule> StepsScratch = new(6);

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

        public int HostStackCount => HostItem != null ? Math.Max(1, HostItem.StackCount) : 0;

        public Vector3 Position => transform.position;

        public Item HostItem => _item != null ? _item : (_item = GetComponent<Item>());

        /// <summary>Nothing in it, for a step that would lose what is (a bucket made into a bot).</summary>
        public bool IsStorageEmpty => !TryGetComponent(out SubstanceContainer liquid) || liquid.IsEmpty;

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

        public void Release(string assetName, int count, Vector3? toward)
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

        public bool TryDryRunCraftStack(string resultAssetName, int resultCount, int hostConsumeCount) =>
            resultCount > 0
            && hostConsumeCount > 0
            && HostItem != null
            && HostStackCount >= hostConsumeCount
            && TryDryRunReplace(resultAssetName);

        public bool TryCraftStack(string resultAssetName, int resultCount, int hostConsumeCount, Hand actorHand)
        {
            Item current = HostItem;
            if (current == null || current.NetworkObject == null || !current.NetworkObject.IsSpawned
                || !current.IsServerInitialized || !TryDryRunCraftStack(resultAssetName, resultCount, hostConsumeCount))
            {
                return false;
            }

            AttachedContainer previousContainer = current.Container;
            Vector2Int? previousSlot = previousContainer != null ? previousContainer.PositionOf(current) : (Vector2Int?)null;
            Vector3 worldPosition = current.transform.position;
            float yaw = current.transform.eulerAngles.y;

            // In-hand / container crafting delivers into the actor's hands/containers; floor crafting stays on the floor.
            Hand deliveryHand = previousContainer != null ? actorHand : null;

            string hostAssetName = Node;
            if (current.IsStackable && current.StackCount > hostConsumeCount)
            {
                if (!current.TryConsume(hostConsumeCount))
                {
                    return false;
                }

                // Host stack still occupies its slot; deliver output to a compatible stack, free hand, or floor.
                if (AssemblyItemSpawner.DeliverStack(
                    resultAssetName, resultCount, deliveryHand, worldPosition,
                    preferredContainer: null, preferredSlot: null, yawDegrees: yaw))
                {
                    return true;
                }

                // Refund consumed count if output delivery failed so materials are never lost.
                current.SetStackCount(current.StackCount + hostConsumeCount);
                return false;
            }

            // Consuming the entire host item/stack: output can reclaim the exact container/hand slot.
            current.Delete();
            if (AssemblyItemSpawner.DeliverStack(
                resultAssetName, resultCount, deliveryHand, worldPosition,
                preferredContainer: previousContainer, preferredSlot: previousSlot, yawDegrees: yaw))
            {
                return true;
            }

            // Refund consumed host item if output delivery failed.
            if (!string.IsNullOrEmpty(hostAssetName))
            {
                AssemblyItemSpawner.DeliverStack(
                    hostAssetName, hostConsumeCount, deliveryHand, worldPosition,
                    preferredContainer: previousContainer, preferredSlot: previousSlot, yawDegrees: yaw);
            }

            return false;
        }

        public bool TryTeardown(AssemblyBoardRecipe board, Vector3? toward) => false;

        public bool TryDryRunBecome(string thing) => HostItem != null && AssemblySpawns.Has(thing);

        public bool TryBecome(string thing, Hand actorHand)
        {
            Item current = HostItem;
            if (current == null || !current.IsServerInitialized || !TryDryRunBecome(thing))
            {
                return false;
            }

            // Held, it comes to life at the actor's feet, not in mid-air at their hand. Hands with no inventory: where it is.
            HumanInventory body = actorHand != null ? actorHand.GetComponentInParent<HumanInventory>() : null;
            Vector3 position = current.Container != null && body != null ? body.transform.position : current.transform.position;
            if (!AssemblySpawns.TrySpawn(thing, position, current.transform.eulerAngles.y))
            {
                return false;
            }

            current.Delete();
            return true;
        }
    }
}
