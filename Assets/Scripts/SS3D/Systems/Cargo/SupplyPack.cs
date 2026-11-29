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
    /// manifest is the pack's name and contents (§5). The pack also picks the crate's style and size and whether
    /// it ships ID-locked.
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
        [Tooltip("None: no department opens it. Otherwise an ID with this access opens the crate's lock, as well as the orderer's.")]
        private AccessLevel _lockAccess = AccessLevel.None;

        [SerializeField]
        [Tooltip("The crate model (tgstation's crate_type). Wooden crates are pried open with a crowbar.")]
        private SupplyCrateStyle _crateStyle = SupplyCrateStyle.Plain;

        [SerializeField]
        [Tooltip("Auto ships a pack of more than six items in a large crate.")]
        private SupplyCrateSize _crateSize = SupplyCrateSize.Auto;

        [SerializeField]
        [Tooltip("Ships with the ID lock topper: it opens for the orderer's ID or one with the lock access. "
            + "Always on with a lock access, and for the Personal, Plasma, Security and Weapons styles.")]
        private bool _secure;

        public string Id => _id;

        public string Category => _category;

        public string Name => _name;

        public int Cost => _cost;

        public string Description => _description;

        public IReadOnlyList<ObjectAssetReference> Contents => _contents;

        public AccessLevel LockAccess => _lockAccess;

        public SupplyCrateStyle CrateStyle => _crateStyle;

        public SupplyCrateSize CrateSize => _crateSize;

        /// <summary>Ships ID-locked: asked for, locked to a department, or a style whose lid always carries the lock. Never a wooden crate.</summary>
        public bool IsSecure => SupplyCrateStyles.CanBeSecure(_crateStyle)
            && (_secure || _lockAccess != AccessLevel.None || SupplyCrateStyles.AlwaysSecure(_crateStyle));

        /// <summary>Ships in the large crate model.</summary>
        public bool ShipsLarge => SupplyCrateStyles.IsLarge(_crateSize, _contents.Count);

        public static SupplyPack Create(string id, string category, string name, int cost,
            IEnumerable<ObjectAssetReference> contents, AccessLevel lockAccess = AccessLevel.None, string description = null,
            SupplyCrateStyle crateStyle = SupplyCrateStyle.Plain, SupplyCrateSize crateSize = SupplyCrateSize.Auto, bool secure = false)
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
                _crateStyle = crateStyle,
                _crateSize = crateSize,
                _secure = secure,
            };
        }
    }
}
