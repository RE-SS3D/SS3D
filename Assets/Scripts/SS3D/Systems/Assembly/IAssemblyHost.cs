using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Mutable held-item input passed to <see cref="AssemblyEngine.TryExecute"/> so real gameplay
    /// and pure EditMode tests share the exact spend/transfer contract.
    /// </summary>
    public interface IAssemblyInput
    {
        AssemblyInputInfo Info { get; }

        /// <summary>Underlying scene <see cref="Item"/>, or null in pure unit tests.</summary>
        Item HeldItem { get; }

        bool CanSpend(int count);

        bool TrySpend(int count);
    }

    /// <summary>
    /// Host contract for an object participating in the assembly graph: a machine frame,
    /// an item being hand-assembled, or a finished machine that can be torn down.
    /// </summary>
    public interface IAssemblyHost
    {
        string Node { get; }

        string BoardAssetName { get; }

        bool Anchored { get; }

        bool PanelOpen { get; }

        /// <summary>True when this host is Intact and unpanelled (defaults true for non-structural hosts).</summary>
        bool IsIntact => true;

        /// <summary>True when this host is a reinforced structure (defaults false).</summary>
        bool IsReinforced => false;

        /// <summary>True when this host has a mechanism, so work on it throws hardware (defaults false: plain stock).</summary>
        bool HasMechanism => false;

        /// <summary>True when this host has no stored materials inside it (defaults true).</summary>
        bool IsStorageEmpty => true;

        /// <summary>True when an openable host (e.g. locker) is open (defaults true for non-openable hosts).</summary>
        bool IsOpen => true;

        /// <summary>True when a lockable host (e.g. locker) is locked (defaults false).</summary>
        bool IsLocked => false;

        /// <summary>True when no loose items rest on this furniture's surface (defaults true).</summary>
        bool IsSurfaceClear => true;

        /// <summary>True when a machine is actively running and must be switched off before teardown (defaults false).</summary>
        bool IsRunning => false;

        /// <summary>Stack count of an item host (defaults 1 for non-stackable or non-item hosts).</summary>
        int HostStackCount => 1;

        Vector3 Position { get; }

        /// <summary>Underlying scene <see cref="Item"/> if this host is an item, else null (prevents self-use).</summary>
        Item HostItem { get; }

        /// <summary>True when this host is an item currently held in either hand of the acting body (decision 20).</summary>
        bool IsInHandsOf(IInteractionSource source);

        /// <summary>
        /// Total stored units filling the slot <paramref name="assetName"/> across all stacks in this host: a machine part of
        /// any grade counts toward its family's basic part (<see cref="StockPartCatalog.SlotKey"/>).
        /// </summary>
        int GetStoredCount(string assetName);

        /// <summary>Dry-run check that storing <paramref name="count"/> units of <paramref name="assetName"/> can succeed.</summary>
        bool CanStore(string assetName, int count);

        /// <summary>
        /// Server: atomically takes <paramref name="count"/> units of <paramref name="assetName"/> from
        /// <paramref name="input"/> and stores them in this host. Spends nothing when it returns false.
        /// </summary>
        bool TryStore(string assetName, int count, IAssemblyInput input);

        /// <summary>
        /// Server: releases <paramref name="count"/> stored units of <paramref name="assetName"/> into the world, on the side
        /// facing <paramref name="toward"/> (the actor) when the host spreads what it drops (<see cref="AssemblyDropSpots"/>).
        /// </summary>
        void Release(string assetName, int count, Vector3? toward);

        /// <summary>Server: updates the host's current graph node and installed circuit board.</summary>
        void SetNode(string node, string boardAssetName);

        /// <summary>Dry-run check that replacing this host with <paramref name="resultAssetName"/> can succeed.</summary>
        bool TryDryRunReplace(string resultAssetName);

        /// <summary>Server: replaces this host with <paramref name="resultAssetName"/>.</summary>
        bool TryReplace(string resultAssetName);

        /// <summary>
        /// Server: tears down a finished machine into a wired frame as bolted as the machine was, dropping contents, board
        /// and parts on the side facing <paramref name="toward"/> (the actor).
        /// </summary>
        bool TryTeardown(AssemblyBoardRecipe board, Vector3? toward);

        bool TryDryRunBecome(string thing) => false;

        /// <summary>Server: the host goes and the thing stands where it was, or at the actor's feet if they held it.</summary>
        bool TryBecome(string thing, Hand actorHand) => false;

        /// <summary>Dry-run check for stack-aware crafting (<see cref="AssemblyOutcomeKind.CraftStack"/>).</summary>
        bool TryDryRunCraftStack(string resultAssetName, int resultCount, int hostConsumeCount) => false;

        /// <summary>Server: consumes <paramref name="hostConsumeCount"/> from this item stack and produces <paramref name="resultCount"/> of <paramref name="resultAssetName"/>.</summary>
        bool TryCraftStack(string resultAssetName, int resultCount, int hostConsumeCount, Hand actorHand) => false;
    }

    /// <summary>
    /// Extension of <see cref="IAssemblyHost"/> for tile and cell steps (walls, windows, girders, floors,
    /// hull holes, wreckage, repairs, and welding an empty machine frame apart).
    /// </summary>
    public interface ITileAssemblyHost : IAssemblyHost
    {
        /// <summary>Client + server dry-run validation for tile/cell placement or removal rules.</summary>
        bool CanApplyTileStep(AssemblyStepRule step, AssemblyInputInfo input);

        /// <summary>Why a step it could otherwise run can't go here, an action message key to tell the builder; null when it can.</summary>
        string RefusalOf(AssemblyStepRule step) => null;

        /// <summary>Server: places a tile on the cell (hull hole, floor tile, girder, machine frame).</summary>
        bool TryPlaceTile(AssemblyStepRule step, IAssemblyInput input, Hand actorHand);

        /// <summary>Server: replaces the placed tile with the next stage (carrying setup, dual-grid names, optional returns).</summary>
        bool TryReplaceTile(AssemblyStepRule step, IAssemblyInput input, Hand actorHand);

        /// <summary>Server: clears the placed tile from <see cref="AssemblyStepRule.Layer"/> and gives optional returns.</summary>
        bool TryRemoveTile(AssemblyStepRule step, Hand actorHand);

        /// <summary>Server: repairs a damaged/cracked tile back to Intact.</summary>
        bool TryRepairTile(AssemblyStepRule step);

        /// <summary>Server: clears turf wreckage on the cell and gives optional returns.</summary>
        bool TryClearWreckage(AssemblyStepRule step, Hand actorHand);
    }
}
