using System;
using System.Collections.Generic;
using SS3D.Systems.Assembly;
using SS3D.Systems.Tile;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>One salvage item stack dropped when a structural furniture object is destroyed.</summary>
    public readonly struct StructuralSalvageDrop
    {
        public readonly string AssetName;
        public readonly int Count;

        public StructuralSalvageDrop(string assetName, int count)
        {
            AssetName = assetName;
            Count = count;
        }
    }

    /// <summary>
    /// Pure rule table for items dropped when furniture is destroyed by damage rather than cleanly dismantled.
    /// Derives from <see cref="AssemblyFurnitureRecipes.Steps"/> (<see cref="AssemblyOutcomeKind.RemoveTile"/>)
    /// with degraded yields (half rounded down, min 1) and material damage substitutions (e.g. glass sheets shatter
    /// into <see cref="AssemblyNames.GlassShard"/>). Plants, plastic chairs, and non-furniture tiles yield nothing.
    /// </summary>
    public static class StructuralSalvageRules
    {
        private static readonly Dictionary<string, StructuralSalvageDrop[]> DropsByAsset = BuildTable();

        /// <summary>
        /// Appends the salvage drops for a destroyed <paramref name="tileObjectSo"/> into <paramref name="results"/>.
        /// Returns true if at least one drop was added.
        /// </summary>
        public static bool TryGetDrops(TileObjectSo tileObjectSo, List<StructuralSalvageDrop> results)
        {
            if (tileObjectSo == null || tileObjectSo.layer != TileLayer.FurnitureBase || results == null)
            {
                return false;
            }

            string assetName = tileObjectSo.PrefabAsset != null ? tileObjectSo.NameString : tileObjectSo.name;
            return TryGetDropsByAssetName(assetName, results);
        }

        /// <summary>
        /// Appends the salvage drops for a destroyed furniture asset name into <paramref name="results"/>.
        /// Returns true if at least one drop was added.
        /// </summary>
        public static bool TryGetDropsByAssetName(string assetName, List<StructuralSalvageDrop> results)
        {
            if (string.IsNullOrEmpty(assetName) || results == null)
            {
                return false;
            }

            if (!DropsByAsset.TryGetValue(assetName, out StructuralSalvageDrop[] drops) || drops.Length == 0)
            {
                return false;
            }

            for (int i = 0; i < drops.Length; i++)
            {
                results.Add(drops[i]);
            }

            return true;
        }

        /// <summary>Degraded salvage count from a clean deconstruction return count: half rounded down, minimum 1.</summary>
        public static int DegradedCount(int cleanReturnCount)
        {
            if (cleanReturnCount <= 0)
            {
                return 0;
            }

            return cleanReturnCount == 1 ? 1 : Math.Max(1, cleanReturnCount / 2);
        }

        /// <summary>Maps a clean deconstruction material to its damaged equivalent when destroyed violently.</summary>
        public static string DegradeMaterial(string assetName)
        {
            if (string.Equals(assetName, AssemblyNames.GlassSheet, StringComparison.Ordinal))
            {
                return AssemblyNames.GlassShard;
            }

            return assetName;
        }

        private static Dictionary<string, StructuralSalvageDrop[]> BuildTable()
        {
            Dictionary<string, StructuralSalvageDrop[]> table = new(StringComparer.Ordinal);
            List<StructuralSalvageDrop> buffer = new(2);

            foreach (AssemblyStepRule rule in AssemblyFurnitureRecipes.Steps)
            {
                if (rule.Outcome != AssemblyOutcomeKind.RemoveTile
                    || rule.Layer != TileLayer.FurnitureBase
                    || string.IsNullOrEmpty(rule.FromNode)
                    || table.ContainsKey(rule.FromNode))
                {
                    continue;
                }

                buffer.Clear();
                AddDegradedDrop(buffer, rule.ReturnAssetName, rule.ReturnCount);
                AddDegradedDrop(buffer, rule.SecondaryReturnAssetName, rule.SecondaryReturnCount);

                if (buffer.Count > 0)
                {
                    table[rule.FromNode] = buffer.ToArray();
                }
            }

            return table;
        }

        private static void AddDegradedDrop(List<StructuralSalvageDrop> target, string assetName, int cleanCount)
        {
            int count = DegradedCount(cleanCount);
            if (string.IsNullOrEmpty(assetName) || count <= 0)
            {
                return;
            }

            string degradedAsset = DegradeMaterial(assetName);
            for (int i = 0; i < target.Count; i++)
            {
                if (string.Equals(target[i].AssetName, degradedAsset, StringComparison.Ordinal))
                {
                    target[i] = new StructuralSalvageDrop(degradedAsset, target[i].Count + count);
                    return;
                }
            }

            target.Add(new StructuralSalvageDrop(degradedAsset, count));
        }
    }
}
