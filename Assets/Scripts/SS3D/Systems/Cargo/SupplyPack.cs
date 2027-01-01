using System;
using System.Collections.Generic;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.IdAccess;
using UnityEngine;

namespace SS3D.Systems.Cargo
{
    /// <summary>How often a coupon is for a pack (/tg/ <c>GLOB.pack_discount_odds</c>).</summary>
    public enum CouponRarity
    {
        None = 0,
        Standard = 1,
        Uncommon = 2,
        Rare = 3,
    }

    /// <summary>
    /// One standing order in the cargo catalog (cargo.md §2): always available from the off-station supplier,
    /// gated by credits rather than stock. It ships as one crate holding <see cref="Contents"/>; the crate's
    /// manifest is the pack's name and contents (§5). The pack also picks the crate's style and whether it ships
    /// ID-locked.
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
        [Tooltip("The department that may order it for itself, free but with a wait (/tg/'s departmental orders). None: only Cargo orders it.")]
        private Department _department;

        [SerializeField]
        private string _name;

        [SerializeField]
        [Min(1)]
        [Tooltip("Cost in credits, charged when the order ships.")]
        private int _cost = 100;

        [SerializeField]
        [TextArea(2, 4)]
        private string _description;

        [SerializeField]
        [Tooltip("Items packed into the crate, in order.")]
        private List<ObjectAssetReference> _contents = new();

        [SerializeField]
        [Min(0)]
        [Tooltip("How many are picked from the items at random, the same one more than once too. 0: every item is packed.")]
        private int _picks;

        [SerializeField]
        [Tooltip("What is listed after a toolbox comes inside it, rather than loose beside it.")]
        private bool _fillsBoxes;

        [SerializeField]
        [Tooltip("The crate itself is what is ordered: nothing is packed in it.")]
        private bool _shipsEmpty;

        [SerializeField]
        [Tooltip("A creature delivered beside the crate, by its NPC catalog id: a MULEbot. Empty for none.")]
        private string _creature;

        [SerializeField]
        [Tooltip("Access bits. 0: the pack asks for none. Otherwise only an ID with this access opens the crate's lock, whoever ordered it.")]
        private ulong _lockAccessBits; // a ulong: Unity can't save a ulong-backed enum

        [SerializeField]
        [Tooltip("Access bits an ID needs to buy it with its own account or for a department (/tg/'s access_view). 0: the same as the lock's.")]
        private ulong _buyAccessBits;

        [SerializeField]
        [Tooltip("A small thing only an account can buy, sent in a case with the buyer's others (/tg/'s goodies).")]
        private bool _goody;

        [SerializeField]
        [Tooltip("How often a coupon is for it. None: never.")]
        private CouponRarity _coupons;

        [SerializeField]
        [Tooltip("The crate model (tgstation's crate_type). Wooden crates are pried open with a crowbar.")]
        private SupplyCrateStyle _crateStyle = SupplyCrateStyle.Plain;

        [SerializeField]
        [Tooltip("Ships with the ID lock topper, which answers to the lock access. "
            + "Always on with a lock access, and for the Personal, Plasma, Security and Weapons styles.")]
        private bool _secure;

        public string Id => _id;

        public string Category => _category;

        /// <summary>The department that may have it free (<see cref="CargoLedger.TryOrderForDepartment"/>); None when only Cargo orders it.</summary>
        public Department Department => _department;

        public string Name => _name;

        public int Cost => _cost;

        public string Description => _description;

        /// <summary>What is packed, or with <see cref="Picks"/> what it is picked from.</summary>
        public IReadOnlyList<ObjectAssetReference> Contents => _contents;

        /// <summary>How many of <see cref="Contents"/> are packed, picked at random for each crate; 0 for all of them.</summary>
        public int Picks => _picks;

        /// <summary>What is listed after something that holds things comes inside it: a toolbox with its tools.</summary>
        public bool FillsBoxes => _fillsBoxes;

        /// <summary>The crate itself is what is ordered, so having no <see cref="Contents"/> is no mistake.</summary>
        public bool ShipsEmpty => _shipsEmpty;

        /// <summary>The goodies this is made of (<see cref="Together"/>), which are packed one after the other; empty for a pack of its own.</summary>
        public IReadOnlyList<SupplyPack> Goodies { get; private set; } = System.Array.Empty<SupplyPack>();

        /// <summary>Each of <see cref="Contents"/> is one piece of a stack, even of what comes ten to the stack.</summary>
        public bool IsByPiece { get; private set; }

        /// <summary>The <see cref="SS3D.Systems.Npc.NpcCatalog"/> id of what is delivered beside the crate, alive; empty for nothing.</summary>
        public string Creature => _creature ?? string.Empty;

        public AccessLevel LockAccess => (AccessLevel)_lockAccessBits;

        /// <summary>What an ID needs to buy it, or to have its department pay.</summary>
        public AccessLevel BuyAccess => _buyAccessBits != 0 ? (AccessLevel)_buyAccessBits : LockAccess;

        /// <summary>A small thing only an account can buy (<see cref="CargoLedger.FreeGoodies"/>).</summary>
        public bool IsGoody => _goody;

        public CouponRarity Coupons => _coupons;

        public SupplyCrateStyle CrateStyle => _crateStyle;

        /// <summary>Ships ID-locked: asked for, locked to a department, or a style whose lid always carries the lock. Never a wooden crate.</summary>
        public bool IsSecure => SupplyCrateStyles.CanBeSecure(_crateStyle)
            && (_secure || _lockAccessBits != 0 || SupplyCrateStyles.AlwaysSecure(_crateStyle));

        public static SupplyPack Create(string id, string category, string name, int cost,
            IEnumerable<ObjectAssetReference> contents, AccessLevel lockAccess = AccessLevel.None, string description = null,
            SupplyCrateStyle crateStyle = SupplyCrateStyle.Plain, bool secure = false,
            Department department = Department.None, string creature = null, bool goody = false,
            AccessLevel buyAccess = AccessLevel.None, CouponRarity coupons = CouponRarity.None, int picks = 0, bool fillsBoxes = false,
            bool shipsEmpty = false)
        {
            return new SupplyPack
            {
                _id = id,
                _category = category,
                _department = department,
                _name = name,
                _cost = cost,
                _description = description,
                _contents = contents != null ? new List<ObjectAssetReference>(contents) : new List<ObjectAssetReference>(),
                _lockAccessBits = (ulong)lockAccess,
                _crateStyle = crateStyle,
                _secure = secure,
                _creature = creature,
                _goody = goody,
                _buyAccessBits = (ulong)buyAccess,
                _coupons = coupons,
                _picks = picks,
                _fillsBoxes = fillsBoxes,
                _shipsEmpty = shipsEmpty,
            };
        }

        /// <summary>What an order from the materials market brings, sheet by sheet.</summary>
        public static SupplyPack OfSheets(CargoOrder order)
        {
            List<ObjectAssetReference> contents = new();
            foreach (SheetOrder line in order.Sheets)
            {
                for (int i = 0; i < line.Amount; i++)
                {
                    contents.Add(line.Material.Sheet);
                }
            }

            SupplyPack sheets = Create(order.PackId, "Materials", order.PackName, order.Cost, contents);
            sheets.IsByPiece = true;
            return sheets;
        }

        /// <summary>Everything one buyer's goodies hold, to pack together.</summary>
        public static SupplyPack Together(IReadOnlyList<SupplyPack> goodies)
        {
            List<ObjectAssetReference> contents = new();
            int cost = 0;
            foreach (SupplyPack goody in goodies)
            {
                contents.AddRange(goody.Contents);
                cost += goody.Cost;
            }

            string name = goodies.Count == 1 ? goodies[0].Name : $"Goodies ×{goodies.Count}";
            SupplyPack together = Create("goodies", goodies[0].Category, name, cost, contents, crateStyle: SupplyCrateStyle.Personal, goody: true);
            together.Goodies = new List<SupplyPack>(goodies);
            return together;
        }
    }
}
