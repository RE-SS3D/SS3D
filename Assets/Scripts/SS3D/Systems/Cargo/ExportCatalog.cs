using System;
using System.Collections.Generic;
using SS3D.Data.AssetDatabases;
using UnityEngine;

namespace SS3D.Systems.Cargo
{
    /// <summary>How a price counts what it is paid for (/tg/ <c>datum/export/get_amount</c>).</summary>
    public enum ExportMeasure : byte
    {
        /// <summary>One price for one object.</summary>
        Each = 0,

        /// <summary>By the piece: a stack of thirty is thirty.</summary>
        Piece = 1,

        /// <summary>By the whole sheets of steel in it.</summary>
        Steel = 2,

        /// <summary>By the whole sheets of glass in it.</summary>
        Glass = 3,

        /// <summary>By the whole sheets of plasma in it.</summary>
        Plasma = 4,

        /// <summary>One price for the tank, and the contents price for how full it is.</summary>
        Tank = 5,

        /// <summary>One price for a canister that still holds gas; an empty one is worth nothing.</summary>
        Canister = 6,

        /// <summary>Anything that can be eaten, except the goods listed.</summary>
        Food = 7,

        /// <summary>A supply crate, unless it's a wooden one.</summary>
        Crate = 8,

        /// <summary>A wooden supply crate.</summary>
        WoodenCrate = 9,
    }

    /// <summary>One line of the price table: what Central pays for a kind of thing (/tg/ <c>datum/export</c>).</summary>
    [Serializable]
    public sealed class ExportRow
    {
        [SerializeField]
        [Tooltip("Stable key: the market remembers how far this price has fallen by it. Unique.")]
        private string _id;

        [SerializeField]
        [Tooltip("What the ledger calls it, in the plural: \"steel sheets\".")]
        private string _name;

        [SerializeField]
        private ExportMeasure _measure;

        [SerializeField]
        [Tooltip("Credits for one of it, before the price falls.")]
        private float _price;

        [SerializeField]
        [Tooltip("Tanks only: credits more for a full one.")]
        private float _contentsPrice;

        [SerializeField]
        [Range(0f, 1f)]
        [Tooltip("How much of its price each one sold takes off (/tg/ k_hit_percentile). 0: the price never falls.")]
        private float _drop = ExportCatalog.DefaultDrop;

        [SerializeField]
        [Tooltip("Seconds a price that fell to nothing takes to come back whole (/tg/ k_recovery_time).")]
        private float _recoverySeconds = ExportCatalog.DefaultRecoverySeconds;

        [SerializeField]
        [Tooltip("What this price is for. For food: what it is not for.")]
        private List<ObjectAssetReference> _goods = new();

        public string Id => _id;

        public string Name => _name;

        public ExportMeasure Measure => _measure;

        public float Price => _price;

        public float ContentsPrice => _contentsPrice;

        public float Drop => _drop;

        public float RecoverySeconds => _recoverySeconds;

        public IReadOnlyList<ObjectAssetReference> Goods => _goods;

        public static ExportRow Create(string id, string name, ExportMeasure measure, float price,
            IEnumerable<ObjectAssetReference> goods, float drop = ExportCatalog.DefaultDrop,
            float recoverySeconds = ExportCatalog.DefaultRecoverySeconds, float contentsPrice = 0f) => new()
        {
            _id = id,
            _name = name,
            _measure = measure,
            _price = price,
            _contentsPrice = contentsPrice,
            _drop = drop,
            _recoverySeconds = recoverySeconds,
            _goods = goods != null ? new List<ObjectAssetReference>(goods) : new List<ObjectAssetReference>(),
        };

        public bool Lists(string assetId)
        {
            foreach (ObjectAssetReference good in _goods)
            {
                if (good != null && good.Id == assetId)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// What Central buys off the cargo shuttle and for how much (cargo.md §7), from /tg/'s export prices. The first row that
    /// pays for a thing is the one that buys it. What no row lists isn't bought. Prices are a balancing pass, so they live on
    /// this asset.
    /// </summary>
    [CreateAssetMenu(menuName = "SS3D/Cargo/Export Catalog", fileName = "ExportCatalog")]
    public sealed class ExportCatalog : ScriptableObject
    {
        /// <summary>/tg/ <c>k_hit_percentile = 0.05</c>.</summary>
        public const float DefaultDrop = 0.05f;

        /// <summary>/tg/ <c>k_recovery_time = 10 MINUTES</c>.</summary>
        public const float DefaultRecoverySeconds = 600f;

        [SerializeField]
        private List<ExportRow> _rows = new();

        public IReadOnlyList<ExportRow> Rows => _rows;

        public static ExportCatalog Create(IEnumerable<ExportRow> rows)
        {
            ExportCatalog catalog = CreateInstance<ExportCatalog>();
            catalog._rows = new List<ExportRow>(rows);
            return catalog;
        }

        /// <summary>Content problems, empty when the table is sound. EditMode tests run this on the shipped asset.</summary>
        public List<string> Validate()
        {
            List<string> problems = new();
            HashSet<string> ids = new();
            Dictionary<string, string> priced = new();
            foreach (ExportRow row in _rows)
            {
                string where = row == null || string.IsNullOrEmpty(row.Id) ? "a row" : row.Id;
                if (row == null || string.IsNullOrEmpty(row.Id) || string.IsNullOrEmpty(row.Name))
                {
                    problems.Add(where + ": needs an id and a name");
                    continue;
                }

                if (!ids.Add(row.Id))
                {
                    problems.Add(where + ": id used twice");
                }

                if (row.Price <= 0f || row.Drop < 0f || row.RecoverySeconds <= 0f)
                {
                    problems.Add(where + ": needs a price and a recovery time");
                }

                bool needsGoods = row.Measure is not (ExportMeasure.Food or ExportMeasure.Crate or ExportMeasure.WoodenCrate);
                if (needsGoods && row.Goods.Count == 0)
                {
                    problems.Add(where + ": lists no goods");
                }

                foreach (ObjectAssetReference good in row.Goods)
                {
                    if (good == null)
                    {
                        problems.Add(where + ": an empty good");
                    }
                    else if (row.Measure != ExportMeasure.Food && !priced.TryAdd(good.Id, row.Id))
                    {
                        problems.Add($"{good.name}: priced by {priced[good.Id]} and {row.Id}");
                    }
                }
            }

            return problems;
        }
    }
}
