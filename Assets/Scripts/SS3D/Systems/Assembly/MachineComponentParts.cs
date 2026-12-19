using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Logging;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// What a finished machine is made of (/tg/'s <c>component_parts</c>, construction.md §9a): its circuit board and every
    /// stock part and cell that went into its frame, held in a hidden, saved container. Cable, glass and steel aren't kept;
    /// teardown makes them anew, as /tg/ does its stacks. A machine built from a frame keeps the very parts that went in;
    /// a mapped one, or one from a save that predates this, gets the basic parts its board lists (/tg/
    /// <c>apply_default_parts</c>), so every machine can be upgraded and comes apart into what it holds. An RPED swaps parts
    /// (<see cref="ServerExchange"/>); teardown drops them (<see cref="MachineTeardown"/>). Nothing else takes one out.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MachineComponentParts : NetworkBehaviour, IMachineParts, IFrameBuiltMachine, IStorageAccessGate
    {
        [SerializeField]
        [Tooltip("The hidden container the board and parts sit in.")]
        private AttachedContainer _container;

        [SerializeField]
        [Tooltip("Parts a mapped machine starts with instead of the basic ones, by asset name (an SMES's high-capacity megacells).")]
        private List<string> _startingParts = new();

        private readonly SyncList<string> _partNames = new();

        private MachineTeardown _teardown;
        private bool _builtFromFrame;
        private bool _suppressRefresh;

        public event Action PartsChanged;

        public AttachedContainer Container => _container;

        public IReadOnlyList<string> PartNames => _partNames;

        public bool AllowsStorageAccess => false;

        /// <summary>The board this machine is built from, read from its teardown host.</summary>
        public string BoardAssetName => Teardown != null ? Teardown.BoardAssetName : string.Empty;

        /// <summary>The machine's maintenance panel is open: the parts are on show and an RPED reaches them.</summary>
        public bool PanelOpen => Teardown != null && Teardown.PanelOpen;

        private MachineTeardown Teardown => _teardown != null ? _teardown : _teardown = GetComponentInParent<MachineTeardown>();

        private bool IsLiveServer => NetworkObject != null && NetworkObject.IsSpawned && IsServerInitialized;

        private void Awake()
        {
            _partNames.OnChange += HandlePartNamesChanged;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            if (_container != null)
            {
                _container.OnContentsChanged += HandleContainerChanged;
            }

            ServerRefresh();
            StartCoroutine(TopUpNextFrame());
        }

        public override void OnStopServer()
        {
            if (_container != null)
            {
                _container.OnContentsChanged -= HandleContainerChanged;
            }

            base.OnStopServer();
        }

        public int TierSum(StockPartFamily family)
        {
            int sum = 0;
            for (int i = 0; i < _partNames.Count; i++)
            {
                if (StockPartCatalog.TryGet(_partNames[i], out StockPartInfo info) && info.Family == family)
                {
                    sum += info.Tier;
                }
            }

            return sum;
        }

        public int Count(StockPartFamily family)
        {
            int count = 0;
            for (int i = 0; i < _partNames.Count; i++)
            {
                if (StockPartCatalog.FamilyOf(_partNames[i]) == family)
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>Server: the frame became this machine; it keeps the board and parts that went in, not basic ones.</summary>
        public void ServerBuiltFromFrame(List<Item> frameParts)
        {
            _builtFromFrame = true;
            if (_container == null || frameParts == null)
            {
                return;
            }

            _suppressRefresh = true;
            try
            {
                DeleteContents();
                for (int i = frameParts.Count - 1; i >= 0; i--)
                {
                    Item item = frameParts[i];
                    string assetName = item != null ? AssemblyToolCheck.ResolveAssetName(item) : null;
                    if (IsKept(assetName) && _container.AddItem(item))
                    {
                        frameParts.RemoveAt(i);
                    }
                }
            }
            finally
            {
                _suppressRefresh = false;
            }

            ServerRefresh();
        }

        /// <summary>
        /// Server: /tg/'s <c>exchange_parts</c>. Swaps every part for the best strictly better part of its family in
        /// <paramref name="replacer"/>, the old one going into it. Returns how many parts were swapped; none with the
        /// maintenance panel shut, as /tg/ swaps only with it open (a bluespace RPED aside).
        /// </summary>
        public int ServerExchange(AttachedContainer replacer)
        {
            if (!IsLiveServer || _container == null || replacer == null || !PanelOpen)
            {
                return 0;
            }

            List<Item> installed = StockItems(_container);
            List<Item> available = StockItems(replacer);
            List<string> installedNames = Names(installed);
            List<string> availableNames = Names(available);
            List<PartExchange.Swap> swaps = PartExchange.Plan(installedNames, availableNames);

            int swapped = 0;
            _suppressRefresh = true;
            try
            {
                foreach (PartExchange.Swap swap in swaps)
                {
                    if (SwapOne(installed[swap.Installed], available[swap.Available], replacer))
                    {
                        swapped++;
                    }
                }
            }
            finally
            {
                _suppressRefresh = false;
            }

            ServerRefresh();
            return swapped;
        }

        /// <summary>
        /// Server: the parts of <paramref name="family"/> it holds become <paramref name="assetIds"/> (a schema 8 save's SMES
        /// cells, <c>SmesBattery.RestoreSetup</c>). The new ones are spawned full. The same parts already held change nothing.
        /// </summary>
        public void ServerReplaceFamily(StockPartFamily family, IReadOnlyList<string> assetIds)
        {
            if (!IsServerInitialized || _container == null || assetIds == null || !SubSystems.TryGet(out ItemSubSystem items))
            {
                return;
            }

            List<Item> held = new();
            List<string> heldIds = new();
            foreach (Item item in _container.Items)
            {
                if (item != null && StockPartCatalog.FamilyOf(AssemblyToolCheck.ResolveAssetName(item)) == family)
                {
                    held.Add(item);
                    heldIds.Add(item.Asset != null ? item.Asset.Id : string.Empty);
                }
            }

            List<string> wanted = new(assetIds);
            heldIds.Sort(StringComparer.Ordinal);
            wanted.Sort(StringComparer.Ordinal);
            if (heldIds.SequenceEqual(wanted))
            {
                return;
            }

            _suppressRefresh = true;
            try
            {
                foreach (Item item in held)
                {
                    ItemLifecycle.ServerDelete(item);
                }

                foreach (string id in wanted)
                {
                    items.SpawnItemInContainer(id, _container);
                }
            }
            finally
            {
                _suppressRefresh = false;
            }

            ServerRefresh();
        }

        /// <summary>"1 SMES circuit board, 5 high-capacity megacells and 1 capacitor": what an RPED and examine list.</summary>
        public static string DescribeParts(IReadOnlyList<string> partNames)
        {
            List<string> order = new();
            Dictionary<string, int> counts = new(StringComparer.Ordinal);
            foreach (string name in partNames)
            {
                if (string.IsNullOrEmpty(name))
                {
                    continue;
                }

                if (counts.TryGetValue(name, out int count))
                {
                    counts[name] = count + 1;
                }
                else
                {
                    counts[name] = 1;
                    order.Add(name);
                }
            }

            List<string> phrases = new(order.Count);
            foreach (string name in order)
            {
                int count = counts[name];
                string display = StockPartCatalog.IsStockPart(name)
                    ? StockPartCatalog.DisplayName(name, count)
                    : AssemblyNames.DisplayName(name, count);
                phrases.Add($"{count} {display}");
            }

            if (phrases.Count <= 1)
            {
                return phrases.Count == 1 ? phrases[0] : string.Empty;
            }

            return string.Join(", ", phrases.GetRange(0, phrases.Count - 1)) + " and " + phrases[^1];
        }

        private bool SwapOne(Item old, Item better, AttachedContainer replacer)
        {
            if (old == null || better == null || old.Container != _container || better.Container != replacer)
            {
                return false;
            }

            // The better part comes in first, so the old one has the slot it leaves in the RPED.
            Vector2Int betterSlot = replacer.PositionOf(better);
            if (!_container.TryFindPositionFor(better, out Vector2Int inSlot)
                || !replacer.TransferItemToOther(better, inSlot, _container))
            {
                return false;
            }

            if (replacer.TryFindPositionFor(old, out Vector2Int outSlot) && _container.TransferItemToOther(old, outSlot, replacer))
            {
                return true;
            }

            // No room for the old part after all: the better one goes back to the slot it just left, which nothing has
            // taken in between, so the machine never ends up holding both.
            if (!_container.TransferItemToOther(better, betterSlot, replacer))
            {
                Log.Error(this, "An RPED swap could not return {part} to the RPED; the machine holds both parts", Logs.ServerOnly, better.name);
            }

            return false;
        }

        private IEnumerator TopUpNextFrame()
        {
            // A frame later, once a frame that built this has handed its parts over (it does so in the spawn frame).
            yield return null;
            if (!_builtFromFrame)
            {
                ServerTopUp();
            }
        }

        /// <summary>Server: adds the board and any basic part its board lists that it lacks; never doubles what's there.</summary>
        public void ServerTopUp()
        {
            if (!IsLiveServer || _container == null
                || !AssemblyRecipes.TryGetBoard(BoardAssetName, out AssemblyBoardRecipe board))
            {
                return;
            }

            _suppressRefresh = true;
            try
            {
                if (CountInContainer(board.BoardAssetName) == 0)
                {
                    AssemblyItemSpawner.TrySpawnIntoContainer(board.BoardAssetName, 1, _container);
                }

                foreach (AssemblyPartRequirement part in board.Parts)
                {
                    if (!StockPartCatalog.IsStockPart(part.AssetName))
                    {
                        continue;
                    }

                    int missing = part.Count - CountInContainer(part.AssetName);
                    string startingPart = StartingPartFor(part.AssetName);
                    for (int i = 0; i < missing; i++)
                    {
                        AssemblyItemSpawner.TrySpawnIntoContainer(startingPart, 1, _container);
                    }
                }
            }
            finally
            {
                _suppressRefresh = false;
            }

            ServerRefresh();
        }

        private string StartingPartFor(string slotKey)
        {
            foreach (string assetName in _startingParts)
            {
                if (string.Equals(StockPartCatalog.SlotKey(assetName), slotKey, StringComparison.Ordinal))
                {
                    return assetName;
                }
            }

            return slotKey;
        }

        private int CountInContainer(string slotKey)
        {
            int count = 0;
            foreach (Item item in _container.Items)
            {
                if (item != null && string.Equals(StockPartCatalog.SlotKey(AssemblyToolCheck.ResolveAssetName(item)), slotKey,
                        StringComparison.Ordinal))
                {
                    count++;
                }
            }

            return count;
        }

        private static bool IsKept(string assetName) =>
            !string.IsNullOrEmpty(assetName) && (StockPartCatalog.IsStockPart(assetName) || AssemblyRecipes.IsCircuitBoard(assetName));

        private static List<Item> StockItems(AttachedContainer container)
        {
            List<Item> items = new();
            foreach (Item item in container.Items)
            {
                if (item != null && StockPartCatalog.IsStockPart(AssemblyToolCheck.ResolveAssetName(item)))
                {
                    items.Add(item);
                }
            }

            return items;
        }

        private static List<string> Names(List<Item> items)
        {
            List<string> names = new(items.Count);
            foreach (Item item in items)
            {
                names.Add(AssemblyToolCheck.ResolveAssetName(item));
            }

            return names;
        }

        private void DeleteContents()
        {
            List<Item> items = new();
            foreach (Item item in _container.Items)
            {
                if (item != null)
                {
                    items.Add(item);
                }
            }

            foreach (Item item in items)
            {
                ItemLifecycle.ServerDelete(item);
            }
        }

        private void ServerRefresh()
        {
            if (!IsLiveServer || _container == null)
            {
                return;
            }

            List<string> latest = new();
            foreach (Item item in _container.Items)
            {
                string assetName = item != null ? AssemblyToolCheck.ResolveAssetName(item) : null;
                if (!string.IsNullOrEmpty(assetName))
                {
                    latest.Add(assetName);
                }
            }

            // Board first, then parts as they sit, so the examine line reads like /tg/'s.
            latest.Sort((a, b) => AssemblyRecipes.IsCircuitBoard(b).CompareTo(AssemblyRecipes.IsCircuitBoard(a)));
            if (SameAs(latest))
            {
                return;
            }

            _partNames.Clear();
            _partNames.AddRange(latest);
            PartsChanged?.Invoke();
        }

        private bool SameAs(List<string> latest)
        {
            if (latest.Count != _partNames.Count)
            {
                return false;
            }

            for (int i = 0; i < latest.Count; i++)
            {
                if (!string.Equals(latest[i], _partNames[i], StringComparison.Ordinal))
                {
                    return false;
                }
            }

            return true;
        }

        private void HandleContainerChanged(AttachedContainer container, Item oldItem, Item newItem, ContainerChangeType type)
        {
            if (!_suppressRefresh)
            {
                ServerRefresh();
            }
        }

        private void HandlePartNamesChanged(SyncListOperation op, int index, string previous, string next, bool asServer)
        {
            // The server raises it itself once a refresh is written; a client once a batch has arrived.
            if (!asServer && op == SyncListOperation.Complete)
            {
                PartsChanged?.Invoke();
            }
        }
    }
}
