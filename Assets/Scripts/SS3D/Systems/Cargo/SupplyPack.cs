using System;
using System.Collections.Generic;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.IdAccess;
using UnityEngine;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// One standing order in the cargo catalog (cargo.md §2): always available from the off-station supplier,
    /// gated by credits rather than stock. It ships as one crate holding <see cref="Contents"/>; the crate's
    /// manifest is the pack's name and contents (§5).
    /// </summary>
    [Serializable]
    public sealed class SupplyPack
    {
        [SerializeField]
        [Tooltip("Stable key: tests and the ledger use it. Unique within the catalog.")]
        private string _id;

        [SerializeField]
        [Tooltip("Tab this pack appears under; one of the catalog's categories.")]
        private string _category;

        [SerializeField]
        private string _name;

        [SerializeField]
        [Min(1)]
        [Tooltip("Cost in credits, deducted when the order is approved (or at once under the threshold).")]
        private int _cost = 100;

        [SerializeField]
        [TextArea(2, 4)]
        private string _description;

        [SerializeField]
        [Tooltip("Items packed into the crate, in order.")]
        private List<ObjectAssetReference> _contents = new();

        [SerializeField]
        [Tooltip("None: a plain crate, pried open with a crowbar. Otherwise the crate is ID-locked to this access (cargo.md §5).")]
        private AccessLevel _lockAccess = AccessLevel.None;

        public string Id => _id;

        public string Category => _category;

        public string Name => _name;

        public int Cost => _cost;

        public string Description => _description;

        public IReadOnlyList<ObjectAssetReference> Contents => _contents;

        public AccessLevel LockAccess => _lockAccess;

        public bool IsLocked => _lockAccess != AccessLevel.None;

        public static SupplyPack Create(string id, string category, string name, int cost,
            IEnumerable<ObjectAssetReference> contents, AccessLevel lockAccess = AccessLevel.None, string description = null)
        {
            return new SupplyPack
            {
                _id = id,
                _category = category,
                _name = name,
                _cost = cost,
                _description = description,
                _contents = contents != null ? new List<ObjectAssetReference>(contents) : new List<ObjectAssetReference>(),
                _lockAccess = lockAccess,
            };
        }
    }
}
