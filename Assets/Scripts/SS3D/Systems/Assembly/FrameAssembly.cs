using System;
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Machine frame assembly host (construction.md §9a): tracks the frame's stage (Empty, Wired, Boarded)
    /// and installed circuit board, stores every spent cable/board/part inside a hidden <see cref="AttachedContainer"/>
    /// (so saving persists stack counts and destruction releases everything), replicates node and stored counts to
    /// clients and late joiners, and swaps to the finished machine on screwdriver completion.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlacedTileObject))]
    public sealed class FrameAssembly : NetworkBehaviour, IInteractionTarget, ITileAssemblyHost,
        IPersistentSetup, IExamineContentProvider, IStorageAccessGate, IBoltLock
    {
        private static readonly List<AssemblyStepRule> StepsScratch = new(4);
        private static readonly List<AssemblyPartRequirement> MissingScratch = new(6);

        [SerializeField] private AttachedContainer _partsContainer;

        private readonly SyncVar<string> _node = new(AssemblyNodes.FrameEmpty);
        private readonly SyncVar<string> _board = new(string.Empty);
        private readonly SyncDictionary<string, int> _storedCounts = new();

        private PlacedTileObject _placed;
        private FloorBolts _bolts;

        /// <summary>Fired on server and clients whenever node, board or installed part counts change.</summary>
        public event Action StateChanged;

        public AttachedContainer PartsContainer => _partsContainer;

        public string Node => string.IsNullOrEmpty(_node.Value) ? AssemblyNodes.FrameEmpty : _node.Value;

        public string BoardAssetName => _board.Value ?? string.Empty;

        public bool Anchored => _bolts == null || _bolts.Anchored;

        /// <summary>A board that needs the frame bolted keeps it bolted while it is in (/tg/'s <c>needs_anchored</c>).</summary>
        public bool BoltLocked => AssemblyRecipes.TryGetBoard(BoardAssetName, out AssemblyBoardRecipe board) && !board.FinishesLoose;

        public bool PanelOpen => false;

        public Vector3 Position => transform.position;

        public Item HostItem => null;

        // Materials move only through assembly steps, never through the storage panel.
        public bool AllowsStorageAccess => false;

        /// <summary>True when the hidden parts container holds nothing.</summary>
        public bool IsStorageEmpty => _partsContainer == null || _partsContainer.Empty;

        public bool HasMechanism => true;

        /// <summary>Welding a machine frame apart requires it to be empty and unbolted (decision 13).</summary>
        public bool CanDeconstruct =>
            string.Equals(Node, AssemblyNodes.FrameEmpty, StringComparison.Ordinal)
            && !Anchored
            && IsStorageEmpty;

        public string SetupKey => "assemblyFrame";

        private bool IsLiveServer => NetworkObject != null && NetworkObject.IsSpawned && IsServerInitialized;

        private bool CanWriteState => NetworkObject == null || !NetworkObject.IsSpawned || IsServerInitialized;

        private void Awake()
        {
            _placed = GetComponent<PlacedTileObject>();
            _bolts = GetComponent<FloorBolts>();
            if (_partsContainer == null)
            {
                _partsContainer = GetComponentInChildren<AttachedContainer>(true);
            }

            _node.OnChange += HandleNodeChanged;
            _board.OnChange += HandleBoardChanged;
            _storedCounts.OnChange += HandleStoredCountsChanged;
            if (_partsContainer != null)
            {
                _partsContainer.OnContentsChanged += HandleContainerChanged;
            }
        }

        private void OnDestroy()
        {
            if (_partsContainer != null)
            {
                _partsContainer.OnContentsChanged -= HandleContainerChanged;
            }
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            ServerRefreshStoredCounts();
            StateChanged?.Invoke();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            StateChanged?.Invoke();
        }

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            AssemblyStepInteraction.CreateForHost(this, StepsScratch);

        public bool IsInHandsOf(IInteractionSource source) => false;

        public int GetStoredCount(string assetName)
        {
            if (string.IsNullOrEmpty(assetName))
            {
                return 0;
            }

            if (IsLiveServer && _partsContainer != null)
            {
                return CountInContainer(assetName);
            }

            return _storedCounts.TryGetValue(assetName, out int synced) ? synced : 0;
        }

        public bool CanStore(string assetName, int count)
        {
            if (!CanWriteState || _partsContainer == null || string.IsNullOrEmpty(assetName) || count <= 0)
            {
                return false;
            }

            // Stackable items can merge into an existing stack with room.
            if (TryFindMergeableStack(assetName, count, out _))
            {
                return true;
            }

            // Otherwise we need a free grid cell in the hidden container.
            return HasFreeSlot();
        }

        public bool TryStore(string assetName, int count, IAssemblyInput input)
        {
            if (!CanStore(assetName, count) || input == null || !input.CanSpend(count))
            {
                return false;
            }

            Item held = input.HeldItem;
            if (held == null)
            {
                return false;
            }

            // Non-stackable or exact stack: move the real item straight into the hidden container.
            bool exactMove = !held.IsStackable || held.StackCount == count;
            if (exactMove)
            {
                if (held.IsStackable && TryFindMergeableStack(assetName, count, out Item existing))
                {
                    if (!input.TrySpend(count))
                    {
                        return false;
                    }

                    existing.SetStackCount(existing.StackCount + count);
                    ServerRefreshStoredCounts();
                    return true;
                }

                if (!_partsContainer.TryFindPositionFor(held, out Vector2Int slot))
                {
                    return false;
                }

                bool moved = held.Container != null
                    ? held.Container.TransferItemToOther(held, slot, _partsContainer)
                    : _partsContainer.AddItemPosition(held, slot);
                if (!moved)
                {
                    return false;
                }

                ServerRefreshStoredCounts();
                return true;
            }

            // Partial spend from a larger stack: merge into an existing stack or spawn a fresh stack of `count`.
            if (TryFindMergeableStack(assetName, count, out Item mergeTarget))
            {
                if (!input.TrySpend(count))
                {
                    return false;
                }

                mergeTarget.SetStackCount(mergeTarget.StackCount + count);
                ServerRefreshStoredCounts();
                return true;
            }

            if (!HasFreeSlot() || !CanResolveItemPrefab(assetName))
            {
                return false;
            }

            if (!input.TrySpend(count))
            {
                return false;
            }

            if (!AssemblyItemSpawner.TrySpawnIntoContainer(assetName, count, _partsContainer))
            {
                // Fallback: don't silently swallow spent materials if the container refused them.
                AssemblyItemSpawner.SpawnDropped(assetName, count, transform.position);
                return false;
            }

            ServerRefreshStoredCounts();
            return true;
        }

        public void Release(string assetName, int count, Vector3? toward)
        {
            if (!CanWriteState || _partsContainer == null || string.IsNullOrEmpty(assetName) || count <= 0)
            {
                return;
            }

            int remaining = count;
            AssemblyDropSpots spots = new(transform, toward, 0f);
            List<Item> matching = new();
            foreach (Item item in _partsContainer.Items)
            {
                if (item != null && FillsSlot(item, assetName))
                {
                    matching.Add(item);
                }
            }

            for (int i = 0; i < matching.Count && remaining > 0; i++)
            {
                Item item = matching[i];
                if (item == null)
                {
                    continue;
                }

                if (item.IsStackable && item.StackCount > remaining)
                {
                    item.SetStackCount(item.StackCount - remaining);
                    AssemblyItemSpawner.SpawnDropped(AssemblyToolCheck.ResolveAssetName(item), remaining, spots.Next());
                    remaining = 0;
                    break;
                }

                int taken = item.IsStackable ? Math.Max(1, item.StackCount) : 1;
                AssemblyItemSpawner.PlaceLooseAt(item, spots.Next());
                remaining -= taken;
            }

            ServerRefreshStoredCounts();
        }

        public void SetNode(string node, string boardAssetName)
        {
            if (!CanWriteState)
            {
                return;
            }

            _node.Value = string.IsNullOrEmpty(node) ? AssemblyNodes.FrameEmpty : node;
            _board.Value = boardAssetName ?? string.Empty;
            StateChanged?.Invoke();
        }

        public bool TryDryRunReplace(string resultAssetName)
        {
            if (_placed == null || string.IsNullOrEmpty(resultAssetName))
            {
                return false;
            }

            TileMap map = TileMaps.MapUnder(_placed);
            if (!SubSystems.TryGet(out TileSubSystem tiles) || map == null || tiles.Construction == null)
            {
                return false;
            }

            if (tiles.GetAsset(resultAssetName) is not TileObjectSo machineSo)
            {
                return false;
            }

            if (!Anchored && BoltLocked)
            {
                return false;
            }

            if (!TileRelocation.TryGetWorkCell(map, _placed, Anchored, transform.position, out Vector2Int cell))
            {
                return false;
            }

            Vector3 world = new(cell.x, 0f, cell.y);
            return map.EvaluateBuild(machineSo, world, _placed.Direction, replaceExisting: true).Length == 0;
        }

        public bool TryReplace(string resultAssetName)
        {
            if (!CanWriteState || !TryDryRunReplace(resultAssetName))
            {
                return false;
            }

            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.Construction == null
                || tiles.GetAsset(resultAssetName) is not TileObjectSo machineSo)
            {
                return false;
            }

            // A loose frame finishes where it stands now, which may not be where it was put down.
            TileMap map = TileMaps.MapUnder(_placed);
            if (!TileRelocation.TryRegisterAtWorkCell(map, _placed, Anchored, transform.position))
            {
                return false;
            }

            bool anchored = Anchored;
            Vector3 world = GridWorld(_placed);
            Direction direction = _placed.Direction;
            float yaw = _placed.YawOffset;

            // Lift the parts out first: replacing the frame deletes what it holds, and the machine may keep some.
            List<Item> parts = new();
            foreach (Item item in _partsContainer.Items)
            {
                if (item != null)
                {
                    parts.Add(item);
                }
            }

            foreach (Item item in parts)
            {
                ItemLifecycle.ServerReleaseInPlace(item, ignoreConditions: true);
            }

            PlaceResult placed = tiles.Construction.On(_placed.MapId).TryPlaceTile(machineSo, world, direction, replaceExisting: true, yaw: yaw);
            if (!placed.Success)
            {
                // Back into the frame; a part it refuses lands beside the frame rather than inside it.
                AssemblyDropSpots refused = null;
                foreach (Item item in parts)
                {
                    if (!_partsContainer.AddItem(item))
                    {
                        refused ??= new AssemblyDropSpots(transform, null, 0f);
                        AssemblyItemSpawner.PlaceLooseAt(item, refused.Next());
                    }
                }

                return false;
            }

            // A built machine holds only what went into it: no starting stock, and it keeps the parts it holds itself.
            if (placed.Instance != null)
            {
                // It comes out as bolted as its frame was (/tg/'s set_anchored(anchored)).
                if (!anchored && placed.Instance.TryGetComponent(out FloorBolts machineBolts))
                {
                    machineBolts.ServerSetBolted(map, false);
                }

                foreach (IFrameBuiltMachine machine in placed.Instance.GetComponentsInChildren<IFrameBuiltMachine>(true))
                {
                    machine.ServerBuiltFromFrame(parts);
                }
            }

            // The other consumed materials belong to the finished machine now; clear them immediately so none linger.
            foreach (Item item in parts)
            {
                ItemLifecycle.ServerDelete(item);
            }

            ItemLifecycle.ServerDeleteContents(gameObject);
            return true;
        }

        public bool TryTeardown(AssemblyBoardRecipe board, Vector3? toward) => false;

        public bool CanApplyTileStep(AssemblyStepRule step, AssemblyInputInfo input) => true;

        public bool TryPlaceTile(AssemblyStepRule step, IAssemblyInput input, Hand actorHand) => false;

        public bool TryReplaceTile(AssemblyStepRule step, IAssemblyInput input, Hand actorHand) => false;

        public bool TryRemoveTile(AssemblyStepRule step, Hand actorHand)
        {
            if (!CanWriteState || _placed == null || !CanDeconstruct)
            {
                return false;
            }

            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.Construction == null)
            {
                return false;
            }

            Vector3 world = GridWorld(_placed);
            Vector3 dropPosition = transform.position;
            if (!tiles.Construction.On(_placed.MapId).TryClearTile(world, step.Layer, _placed.Direction).Success)
            {
                return false;
            }

            if (!string.IsNullOrEmpty(step.ReturnAssetName) && step.ReturnCount > 0)
            {
                AssemblyItemSpawner.GiveOrDrop(step.ReturnAssetName, step.ReturnCount, actorHand, dropPosition);
            }

            return true;
        }

        public bool TryRepairTile(AssemblyStepRule step) => false;

        public bool TryClearWreckage(AssemblyStepRule step, Hand actorHand) => false;

        private static Vector3 GridWorld(PlacedTileObject placed) => new(placed.WorldOrigin.x, 0f, placed.WorldOrigin.y);

        /// <summary>
        /// Server: an RPED used on a boarded frame (/tg/ <c>install_parts_from_part_replacer</c>) moves in the best-grade parts
        /// it carries for every stock-part slot still empty. Cable, glass and steel still go in by hand. Returns how many.
        /// </summary>
        public int ServerFillFromReplacer(AttachedContainer replacer)
        {
            if (!CanWriteState || replacer == null || _partsContainer == null
                || !string.Equals(Node, AssemblyNodes.FrameBoarded, StringComparison.Ordinal))
            {
                return 0;
            }

            AssemblyRecipes.GetMissingParts(this, MissingScratch);
            List<(string SlotKey, int Count)> missing = new();
            foreach (AssemblyPartRequirement part in MissingScratch)
            {
                if (StockPartCatalog.IsStockPart(part.AssetName))
                {
                    missing.Add((part.AssetName, part.Count));
                }
            }

            List<Item> carried = new();
            List<string> names = new();
            foreach (Item item in replacer.Items)
            {
                if (item != null)
                {
                    carried.Add(item);
                    names.Add(AssemblyToolCheck.ResolveAssetName(item));
                }
            }

            int moved = 0;
            foreach (int pick in PartExchange.PlanFill(missing, names))
            {
                Item item = carried[pick];
                if (_partsContainer.TryFindPositionFor(item, out Vector2Int slot) && replacer.TransferItemToOther(item, slot, _partsContainer))
                {
                    moved++;
                }
            }

            ServerRefreshStoredCounts();
            return moved;
        }

        /// <summary>Server: initializes a freshly placed teardown frame as wired with 5 cable stored inside.</summary>
        public void ServerInitializeWired()
        {
            if (!CanWriteState)
            {
                return;
            }

            if (_partsContainer != null)
            {
                AssemblyItemSpawner.TrySpawnIntoContainer(AssemblyNames.ElectricalCable, AssemblyRecipes.WiringCableCount, _partsContainer);
            }

            SetNode(AssemblyNodes.FrameWired, string.Empty);
            ServerRefreshStoredCounts();
        }

        public string CaptureSetup()
        {
            if (string.Equals(Node, AssemblyNodes.FrameEmpty, StringComparison.Ordinal)
                && string.IsNullOrEmpty(BoardAssetName))
            {
                return null;
            }

            return JsonUtility.ToJson(new FrameSetup
            {
                node = Node,
                board = BoardAssetName,
            });
        }

        public void RestoreSetup(string json)
        {
            if (!CanWriteState)
            {
                return;
            }

            FrameSetup setup = new() { node = AssemblyNodes.FrameEmpty, board = string.Empty };
            if (!string.IsNullOrEmpty(json))
            {
                JsonUtility.FromJsonOverwrite(json, setup);
            }

            SetNode(setup.node, setup.board);
            ServerRefreshStoredCounts();
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (sections == null)
            {
                return;
            }

            string currentNode = Node;
            if (string.Equals(currentNode, AssemblyNodes.FrameEmpty, StringComparison.Ordinal))
            {
                sections.Add(new ExamineSection(ExamineText.Get(AssemblyExamineKeys.FrameEmpty, AssemblyExamineKeys.FrameEmptyFallback)));
                sections.Add(new ExamineSection(Anchored
                    ? ExamineText.Get(AssemblyExamineKeys.FrameBoltedEmpty, AssemblyExamineKeys.FrameBoltedEmptyFallback)
                    : ExamineText.Get(AssemblyExamineKeys.FrameLooseEmpty, AssemblyExamineKeys.FrameLooseEmptyFallback)));
                return;
            }

            if (string.Equals(currentNode, AssemblyNodes.FrameWired, StringComparison.Ordinal))
            {
                sections.Add(new ExamineSection(ExamineText.Get(AssemblyExamineKeys.FrameWired, AssemblyExamineKeys.FrameWiredFallback)));
                sections.Add(new ExamineSection(Anchored
                    ? ExamineText.Get(AssemblyExamineKeys.FrameBolted, AssemblyExamineKeys.FrameBoltedFallback)
                    : ExamineText.Get(AssemblyExamineKeys.FrameLoose, AssemblyExamineKeys.FrameLooseFallback)));
                return;
            }

            if (string.Equals(currentNode, AssemblyNodes.FrameBoarded, StringComparison.Ordinal)
                && AssemblyRecipes.TryGetBoard(BoardAssetName, out AssemblyBoardRecipe board))
            {
                sections.Add(new ExamineSection(ExamineText.Get(
                    AssemblyExamineKeys.FrameBoard, AssemblyExamineKeys.FrameBoardFallback, board.DisplayName)));

                AssemblyRecipes.GetMissingParts(this, MissingScratch);
                if (MissingScratch.Count > 0)
                {
                    string list = AssemblyCircuitBoard.FormatParts(MissingScratch);
                    sections.Add(new ExamineSection(ExamineText.Get(
                        AssemblyExamineKeys.FrameMissingParts, AssemblyExamineKeys.FrameMissingPartsFallback, list)));
                    sections.Add(new ExamineSection(Anchored
                        ? ExamineText.Get(AssemblyExamineKeys.FrameBolted, AssemblyExamineKeys.FrameBoltedFallback)
                        : ExamineText.Get(AssemblyExamineKeys.FrameLoose, AssemblyExamineKeys.FrameLooseFallback)));
                }
                else if (Anchored || board.FinishesLoose)
                {
                    sections.Add(new ExamineSection(ExamineText.Get(
                        AssemblyExamineKeys.FrameReadyBolted, AssemblyExamineKeys.FrameReadyBoltedFallback, board.DisplayName)));
                }
                else
                {
                    sections.Add(new ExamineSection(ExamineText.Get(
                        AssemblyExamineKeys.FrameReadyUnbolted, AssemblyExamineKeys.FrameReadyUnboltedFallback)));
                }
            }
        }

        private void ServerRefreshStoredCounts()
        {
            if (!CanWriteState)
            {
                return;
            }

            Dictionary<string, int> latest = new(StringComparer.Ordinal);
            if (_partsContainer != null)
            {
                foreach (Item item in _partsContainer.Items)
                {
                    if (item == null)
                    {
                        continue;
                    }

                    string assetName = StockPartCatalog.SlotKey(AssemblyToolCheck.ResolveAssetName(item));
                    if (string.IsNullOrEmpty(assetName))
                    {
                        continue;
                    }

                    int add = item.IsStackable ? Math.Max(1, item.StackCount) : 1;
                    latest[assetName] = latest.TryGetValue(assetName, out int existing) ? existing + add : add;
                }
            }

            // Remove gone entries, update changed ones.
            List<string> toRemove = null;
            foreach (KeyValuePair<string, int> pair in _storedCounts)
            {
                if (!latest.ContainsKey(pair.Key))
                {
                    (toRemove ??= new List<string>()).Add(pair.Key);
                }
            }

            if (toRemove != null)
            {
                for (int i = 0; i < toRemove.Count; i++)
                {
                    _storedCounts.Remove(toRemove[i]);
                }
            }

            foreach (KeyValuePair<string, int> pair in latest)
            {
                if (!_storedCounts.TryGetValue(pair.Key, out int current) || current != pair.Value)
                {
                    _storedCounts[pair.Key] = pair.Value;
                }
            }

            StateChanged?.Invoke();
        }

        private int CountInContainer(string assetName)
        {
            int total = 0;
            foreach (Item item in _partsContainer.Items)
            {
                if (item != null && FillsSlot(item, assetName))
                {
                    total += item.IsStackable ? Math.Max(1, item.StackCount) : 1;
                }
            }

            return total;
        }

        // Counts, releases and the synced counts go by slot: a high-capacity megacell fills a megacell slot.
        private static bool FillsSlot(Item item, string slotKey) =>
            string.Equals(StockPartCatalog.SlotKey(AssemblyToolCheck.ResolveAssetName(item)), slotKey, StringComparison.Ordinal);

        private bool TryFindMergeableStack(string assetName, int addCount, out Item stack)
        {
            foreach (Item item in _partsContainer.Items)
            {
                if (item != null
                    && item.IsStackable
                    && string.Equals(AssemblyToolCheck.ResolveAssetName(item), assetName, StringComparison.Ordinal)
                    && ItemStackRules.CanMerge(item.StackCount, addCount, item.MaxStackSize))
                {
                    stack = item;
                    return true;
                }
            }

            stack = null;
            return false;
        }

        private bool HasFreeSlot()
        {
            Vector2Int size = _partsContainer.Size;
            for (int y = 0; y < size.y; y++)
            {
                for (int x = 0; x < size.x; x++)
                {
                    if (_partsContainer.ItemAt(new Vector2Int(x, y)) == null)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool CanResolveItemPrefab(string assetName) =>
            SubSystems.TryGet(out TileSubSystem tiles)
            && SubSystems.TryGet(out ItemSubSystem _)
            && tiles.GetAsset(assetName) is ItemObjectSo itemSo
            && itemSo.PrefabAsset != null;

        private void HandleContainerChanged(AttachedContainer container, Item oldItem, Item newItem, ContainerChangeType type)
        {
            if (IsLiveServer)
            {
                ServerRefreshStoredCounts();
            }
        }

        private void HandleNodeChanged(string previous, string next, bool asServer) => StateChanged?.Invoke();

        private void HandleBoardChanged(string previous, string next, bool asServer) => StateChanged?.Invoke();

        private void HandleStoredCountsChanged(SyncDictionaryOperation op, string key, int value, bool asServer) =>
            StateChanged?.Invoke();

        [Serializable]
        private sealed class FrameSetup
        {
            public string node;
            public string board;
        }
    }
}
