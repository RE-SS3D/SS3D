using System.Collections.Generic;
using SS3D.Systems.IdAccess;
using UnityEngine;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// What the cargo ordering console sells and the station budget's rules (cargo.md §2–§4). Catalog
    /// contents, prices and the approval threshold are a balancing pass (§12), so they live on this asset,
    /// not in code.
    /// </summary>
    [CreateAssetMenu(menuName = "SS3D/Cargo/Supply Catalog", fileName = "SupplyCatalog")]
    public sealed class SupplyCatalog : ScriptableObject
    {
        public const int DefaultStartingBudget = 3000;
        public const int DefaultApprovalThreshold = 500;
        public const int DefaultStipend = 150;
        public const int DefaultStipendIntervalSeconds = 300;
        public const int DefaultDeliverySeconds = 60;

        [SerializeField]
        [Min(0)]
        [Tooltip("The shared station budget at round start.")]
        private int _startingBudget = DefaultStartingBudget;

        [SerializeField]
        [Min(0)]
        [Tooltip("Orders costing more than this wait for approval at the console (§3).")]
        private int _approvalThreshold = DefaultApprovalThreshold;

        [SerializeField]
        [Tooltip("Access bits an approver's ID needs: Quartermaster or a Head of Staff (§3). Command until a Quartermaster job exists.")]
        private ulong _approvalAccessBits = (ulong)AccessLevel.Command; // a ulong: Unity can't save a ulong-backed enum

        [SerializeField]
        [Min(0)]
        [Tooltip("The standard operations stipend, posted to the ledger as its own line (§4). 0 turns it off.")]
        private int _stipend = DefaultStipend;

        [SerializeField]
        [Min(1)]
        [Tooltip("Seconds of round time between stipends.")]
        private int _stipendIntervalSeconds = DefaultStipendIntervalSeconds;

        [SerializeField]
        [Min(0)]
        [Tooltip("Seconds from approval until the crate arrives on the cargo pad (first pass, §2).")]
        private int _deliverySeconds = DefaultDeliverySeconds;

        [SerializeField]
        [Tooltip("Tab order. Every pack's category must be one of these.")]
        private List<string> _categories = new();

        [SerializeField]
        private List<SupplyPack> _packs = new();

        public int StartingBudget => _startingBudget;

        public int ApprovalThreshold => _approvalThreshold;

        public AccessLevel ApprovalAccess => (AccessLevel)_approvalAccessBits;

        public int Stipend => _stipend;

        public int StipendIntervalSeconds => Mathf.Max(1, _stipendIntervalSeconds);

        public int DeliverySeconds => _deliverySeconds;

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
        public List<string> Validate(int maxPacks, int maxCategories)
        {
            List<string> problems = new();
            if (_packs.Count > maxPacks)
            {
                problems.Add($"{_packs.Count} packs; the console sends at most {maxPacks}");
            }

            if (_categories.Count > maxCategories)
            {
                problems.Add($"{_categories.Count} categories; the console sends at most {maxCategories}");
            }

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
                if (pack.Contents.Count == 0) problems.Add(where + ": ships an empty crate");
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

        public static SupplyCatalog Create(IEnumerable<string> categories, IEnumerable<SupplyPack> packs,
            int startingBudget = DefaultStartingBudget, int approvalThreshold = DefaultApprovalThreshold,
            int stipend = DefaultStipend, int stipendIntervalSeconds = DefaultStipendIntervalSeconds,
            int deliverySeconds = DefaultDeliverySeconds, AccessLevel approvalAccess = AccessLevel.Command)
        {
            SupplyCatalog catalog = CreateInstance<SupplyCatalog>();
            catalog._categories = new List<string>(categories);
            catalog._packs = new List<SupplyPack>(packs);
            catalog._startingBudget = startingBudget;
            catalog._approvalThreshold = approvalThreshold;
            catalog._stipend = stipend;
            catalog._stipendIntervalSeconds = stipendIntervalSeconds;
            catalog._deliverySeconds = deliverySeconds;
            catalog._approvalAccessBits = (ulong)approvalAccess;
            return catalog;
        }
    }
}
