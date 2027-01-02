using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// What the cargo ordering console sells and its ordering rules (cargo.md §2–§4). Catalog
    /// contents and prices are a balancing pass (§12), so they live on this asset,
    /// not in code.
    /// </summary>
    [CreateAssetMenu(menuName = "SS3D/Cargo/Supply Catalog", fileName = "SupplyCatalog")]
    public sealed class SupplyCatalog : ScriptableObject
    {
        [SerializeField]
        [Tooltip("Tab order. Every pack's category must be one of these.")]
        private List<string> _categories = new();

        [SerializeField]
        private List<SupplyPack> _packs = new();

        public IReadOnlyList<string> Categories => _categories;

        public IReadOnlyList<SupplyPack> Packs => _packs;

        public SupplyPack At(int index) => index >= 0 && index < _packs.Count ? _packs[index] : null;

        public int IndexOf(string id)
        {
            for (int i = 0; i < _packs.Count; i++)
            {
                if (_packs[i] != null && _packs[i].Id == id)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Content problems, empty when the catalog is sound. EditMode tests run this on the shipped asset.</summary>
        public List<string> Validate()
        {
            List<string> problems = new();
            HashSet<string> ids = new();
            HashSet<string> used = new();
            for (int i = 0; i < _packs.Count; i++)
            {
                SupplyPack pack = _packs[i];
                string where = pack == null || string.IsNullOrEmpty(pack.Id) ? $"pack {i}" : pack.Id;
                if (pack == null)
                {
                    problems.Add(where + ": empty entry");
                    continue;
                }

                if (string.IsNullOrEmpty(pack.Id)) problems.Add(where + ": no id");
                else if (!ids.Add(pack.Id)) problems.Add(where + ": duplicate id");
                if (string.IsNullOrEmpty(pack.Name)) problems.Add(where + ": no name");
                if (pack.Cost <= 0) problems.Add(where + ": costs nothing");
                if (!_categories.Contains(pack.Category)) problems.Add($"{where}: unknown category '{pack.Category}'");
                if (pack.Contents.Count == 0 && pack.Creature.Length == 0 && !pack.ShipsEmpty) problems.Add(where + ": ships an empty crate");
                for (int j = 0; j < pack.Contents.Count; j++)
                {
                    if (pack.Contents[j] == null) problems.Add($"{where}: item {j} is empty");
                }

                used.Add(pack.Category);
            }

            foreach (string category in _categories)
            {
                if (!used.Contains(category)) problems.Add($"category '{category}' has no packs");
            }

            return problems;
        }

        public static SupplyCatalog Create(IEnumerable<string> categories, IEnumerable<SupplyPack> packs)
        {
            SupplyCatalog catalog = CreateInstance<SupplyCatalog>();
            catalog._categories = new List<string>(categories);
            catalog._packs = new List<SupplyPack>(packs);
            return catalog;
        }
    }
}
