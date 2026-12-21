#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Data;
using SS3D.Data.AssetDatabases;
using SS3D.Data.Generated;
using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// A kind of machine part a circuit board asks for, any grade of which fills the slot (/tg/'s <c>/datum/stock_part</c>
    /// and <c>power_store</c> types, construction.md §9a).
    /// </summary>
    public enum StockPartFamily : byte
    {
        None = 0,
        Capacitor = 1,
        ScanningModule = 2,
        Manipulator = 3,
        MicroLaser = 4,
        MatterBin = 5,
        PowerCell = 6,
        Megacell = 7,
    }

    /// <summary>One machine part: its family and grade (1 is the basic part).</summary>
    public readonly struct StockPartInfo
    {
        public readonly string AssetName;
        public readonly StockPartFamily Family;
        public readonly int Tier;
        public readonly string DisplayName;
        public readonly string Description;

        public StockPartInfo(string assetName, StockPartFamily family, int tier, string displayName, string description)
        {
            AssetName = assetName;
            Family = family;
            Tier = tier;
            DisplayName = displayName;
            Description = description;
        }
    }

    /// <summary>
    /// Every machine part by asset name, with its family and grade, read from the <see cref="StockPart"/> on each prefab in
    /// the item database. Stock parts copy /tg/'s <c>code/modules/research/stock_parts.dm</c> (rating 1–4; /tg/'s servo is the
    /// manipulator here). Cells are graded by capacity, as /tg/ rates a <c>power_store</c> by its max charge. A board slot
    /// asks for the family's basic part (<see cref="BaseAssetName"/>), and any grade of that family fills it.
    /// </summary>
    public static class StockPartCatalog
    {
        private static readonly List<StockPartInfo> None = new();
        private static readonly Dictionary<string, StockPartInfo> NoneByName = new(StringComparer.Ordinal);
        private static List<StockPartInfo> AllCache;
        private static Dictionary<string, StockPartInfo> ByNameCache;

        /// <summary>Every part, by family and then grade.</summary>
        public static IReadOnlyList<StockPartInfo> All => Built() ? AllCache : None;

        /// <summary>The part's family and grade; false for anything that isn't a machine part.</summary>
        public static bool TryGet(string assetName, out StockPartInfo info)
        {
            if (string.IsNullOrEmpty(assetName))
            {
                info = default;
                return false;
            }

            return (Built() ? ByNameCache : NoneByName).TryGetValue(assetName, out info);
        }

        public static bool IsStockPart(string assetName) => TryGet(assetName, out _);

        public static StockPartFamily FamilyOf(string assetName) =>
            TryGet(assetName, out StockPartInfo info) ? info.Family : StockPartFamily.None;

        public static int TierOf(string assetName) => TryGet(assetName, out StockPartInfo info) ? info.Tier : 0;

        /// <summary>The basic part of a family: the name a board's parts list uses for its slot.</summary>
        public static string BaseAssetName(StockPartFamily family)
        {
            IReadOnlyList<StockPartInfo> all = All;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].Family == family && all[i].Tier == 1)
                {
                    return all[i].AssetName;
                }
            }

            return string.Empty;
        }

        /// <summary>
        /// The slot an item fills on a board's parts list: the family's basic part for a machine part of any grade, and
        /// the asset name itself for anything else (cable, glass and steel stay matched by name).
        /// </summary>
        public static string SlotKey(string assetName) =>
            TryGet(assetName, out StockPartInfo info) ? BaseAssetName(info.Family) : assetName ?? string.Empty;

        /// <summary>Lower-case name for examine and chat, plural when <paramref name="count"/> isn't 1.</summary>
        public static string DisplayName(string assetName, int count = 1)
        {
            if (!TryGet(assetName, out StockPartInfo info))
            {
                return assetName ?? string.Empty;
            }

            return count == 1 ? info.DisplayName : info.DisplayName + "s";
        }

#if UNITY_EDITOR
        /// <summary>Editor: read the prefabs again, after a recipe changed them.</summary>
        public static void ClearCache()
        {
            AllCache = null;
            ByNameCache = null;
        }
#endif

        // An empty database isn't loaded yet: it is read again next time rather than kept as an empty catalog.
        private static bool Built()
        {
            if (ByNameCache != null)
            {
                return true;
            }

            List<StockPartInfo> all = new();
            AssetDatabase database = Assets.GetDatabase(AssetDatabases.Items);
            if (database != null && database.Assets != null)
            {
                foreach (Object asset in database.Assets.Values)
                {
                    if (asset is GameObject prefab && prefab.TryGetComponent(out StockPart part))
                    {
                        all.Add(new StockPartInfo(prefab.name, part.Family, part.Tier, part.DisplayName, part.Description));
                    }
                }
            }

            all.Sort((a, b) => a.Family != b.Family ? a.Family.CompareTo(b.Family)
                : a.Tier != b.Tier ? a.Tier.CompareTo(b.Tier)
                : string.CompareOrdinal(a.AssetName, b.AssetName));

            if (all.Count == 0)
            {
                return false;
            }

            Dictionary<string, StockPartInfo> byName = new(StringComparer.Ordinal);
            foreach (StockPartInfo info in all)
            {
                byName[info.AssetName] = info;
            }

            AllCache = all;
            ByNameCache = byName;
            return true;
        }
    }

    /// <summary>
    /// The parts a finished machine holds (/tg/'s <c>component_parts</c>): its circuit board and every stock part and cell
    /// that went into it. A machine whose numbers depend on its parts reads them here and listens for
    /// <see cref="PartsChanged"/> (/tg/ <c>RefreshParts</c>).
    /// </summary>
    public interface IMachineParts
    {
        /// <summary>Server and clients: the parts changed (built, swapped by an RPED, loaded).</summary>
        event Action PartsChanged;

        /// <summary>The asset names of what it holds, the board included.</summary>
        IReadOnlyList<string> PartNames { get; }

        /// <summary>Sum of the grades of every part of <paramref name="family"/> it holds (0 when it holds none).</summary>
        int TierSum(StockPartFamily family);

        /// <summary>How many parts of <paramref name="family"/> it holds.</summary>
        int Count(StockPartFamily family);

        /// <summary>
        /// Server: the parts of <paramref name="family"/> it holds become these, by asset id (a schema 8 save's SMES cells).
        /// The one writer of a machine's parts stays the machine's parts component.
        /// </summary>
        void ServerReplaceFamily(StockPartFamily family, IReadOnlyList<string> assetIds);
    }
}
