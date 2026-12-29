using System;
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Rendering.URP;
using SS3D.Systems.IngameConsoleSystem;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;
using Random = UnityEngine.Random;

namespace SS3D.Systems.Vending
{
    /// <summary>
    /// The goods behind a vending machine's glass: copies of the real products' meshes on its shelves, as many as it has left. A
    /// product without a row, too big for the shelves or contraband, doesn't show.
    /// They are only a look, with no colliders and nothing to pick up; what is in stock stays the server's, which sends how
    /// many of each are left. The front ones stay longest, as if the row moved up. Once the glass is broken
    /// (<see cref="MachineGlass"/>), every hit makes a few of the real goods fall out; the rest stay for sale. They rattle on
    /// their shelves whenever the machine rocks (<see cref="HitWobble"/>). The machine beside it is the <see cref="IVendorStock"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VendorShelves : NetworkBehaviour
    {
        [Serializable]
        private struct Row
        {
            [Tooltip("Where the row starts: the middle of its front, on the shelf (on the rail, if they hang). +Z looks out of the machine.")]
            public Transform Place;

            [Tooltip("Which of the machine's products stands here (its number in Products To Dispense, from 0).")]
            public int Product;

            [Min(1)]
            [Tooltip("How many stand side by side; the rest go behind them.")]
            public int Across;

            [Min(0)]
            [Tooltip("How many there is room for; the rest wait out of sight. 0: all of them show.")]
            public int Most;

            [Tooltip("They hang from Place by their tops, and swing when the machine is hit.")]
            public bool Hangs;

            [Tooltip("From one to the next: to the side, and back (metres).")]
            public Vector2 Spacing;

            [Tooltip("How each is turned, from how the item lies on the floor (degrees).")]
            public Vector3 Turn;

            [Min(0.01f)]
            [Tooltip("Their size against the real item's.")]
            public float Size;
        }

        [SerializeField]
        private Row[] _rows = Array.Empty<Row>();

        [SerializeField]
        [Tooltip("How many goods fall out at the hit that breaks the glass and at each one after it (least, most).")]
        private Vector2Int _lostPerHit = new(1, 2);

        [SerializeField]
        [Range(0f, 40f)]
        [Tooltip("How far the hardest hit tips the goods on their shelves (degrees).")]
        private float _rattleLean = 16f;

        [SerializeField]
        [Range(0f, 0.1f)]
        [Tooltip("How high the hardest hit makes them hop (metres).")]
        private float _rattleHop = 0.02f;

        [SerializeField]
        [Range(0.1f, 2f)]
        [Tooltip("How long until they stand still again (seconds). A little longer than the machine itself.")]
        private float _rattleSeconds = 0.7f;

        [SerializeField]
        [Range(0.5f, 8f)]
        [Tooltip("How many times they tip over and back meanwhile.")]
        private float _rattleRocks = 3.5f;

        private readonly SyncList<byte> _stock = new();

        private readonly Dictionary<int, List<ShelfGood>> _goods = new();

        private IVendorStock _vendor;

        private MachineGlass _glass;

        private HitWobble _wobble;

        private float _rattled;

        private float _blow;

        /// <summary>Looked up on first use: the map spawns placed machines before their Awake has run.</summary>
        private IVendorStock Vendor => _vendor ??= GetComponent<IVendorStock>();

        public int RowCount => _rows.Length;

        /// <summary>How many of <paramref name="row"/> are on show.</summary>
        public int ShownIn(int row) =>
            _goods.TryGetValue(row, out List<ShelfGood> goods) ? goods.FindAll(good => good.Copy.activeSelf).Count : 0;

        public override void OnStartServer()
        {
            base.OnStartServer();
            for (int i = 0; i < Vendor.ProductCount; i++)
            {
                _stock.Add(ToByte(Vendor.StockOf(i)));
            }

            Vendor.ServerStockChanged += ServerCount;
            if (TryGetComponent(out _glass))
            {
                _glass.ServerHitOpen += ServerSpill;
            }
        }

        public override void OnStopServer()
        {
            Vendor.ServerStockChanged -= ServerCount;
            if (_glass != null)
            {
                _glass.ServerHitOpen -= ServerSpill;
            }

            _stock.Clear();
            base.OnStopServer();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            _stock.OnChange += OnStockChanged;
            if (TryGetComponent(out _wobble))
            {
                _wobble.ClientRocked += Rattle;
            }

            ShowAll();
        }

        public override void OnStopClient()
        {
            _stock.OnChange -= OnStockChanged;
            if (_wobble != null)
            {
                _wobble.ClientRocked -= Rattle;
            }

            base.OnStopClient();
        }

        /// <summary>
        /// Puts <paramref name="count"/> of its product in <paramref name="row"/>, or as many as it has room for, making the copies
        /// it has not made yet.
        /// </summary>
        public void Show(int row, int count)
        {
            if (!_goods.TryGetValue(row, out List<ShelfGood> goods))
            {
                goods = new List<ShelfGood>();
                _goods.Add(row, goods);
            }

            Row shelf = _rows[row];
            count = shelf.Most > 0 ? Mathf.Min(count, shelf.Most) : count;
            if (goods.Count < count && TryGetProduct(shelf.Product, out Item product))
            {
                while (goods.Count < count && TryStand(shelf, product, goods.Count, out ShelfGood good))
                {
                    goods.Add(good);
                }
            }

            for (int i = 0; i < goods.Count; i++)
            {
                goods[i].Copy.SetActive(i < count);
            }
        }

        /// <summary>Puts all of them where they are <paramref name="t"/> (0 to 1) into the rattle from <paramref name="blow"/> (-1 to 1).</summary>
        public void Pose(float t, float blow)
        {
            foreach (List<ShelfGood> row in _goods.Values)
            {
                foreach (ShelfGood good in row)
                {
                    good.Pose(t, blow, _rattleRocks, _rattleLean, _rattleHop);
                }
            }
        }

        private void Awake() => enabled = false;

        /// <summary>Runs only while they rattle.</summary>
        private void LateUpdate()
        {
            _rattled += Time.deltaTime;
            if (_rattled < _rattleSeconds)
            {
                Pose(_rattled / _rattleSeconds, _blow);
                return;
            }

            enabled = false;
        }

        private void OnDisable() => Pose(1f, 0f);

        private void Rattle(float blow, float luck)
        {
            _blow = blow;
            _rattled = 0f;
            enabled = true;
        }

        private static byte ToByte(int stock) => (byte)Mathf.Clamp(stock, 0, byte.MaxValue);

        private void ServerCount(int product) => _stock[product] = ToByte(Vendor.StockOf(product));

        /// <summary>A few goods fall out, each from another shelf while more than one has any left.</summary>
        private void ServerSpill()
        {
            int left = Random.Range(_lostPerHit.x, _lostPerHit.y + 1);
            int empty = 0;
            for (int i = Random.Range(0, _rows.Length); left > 0 && empty < _rows.Length; i++)
            {
                Row row = _rows[i % _rows.Length];
                int across = Mathf.Max(1, row.Across);
                Vector3 spot = new((Random.Range(0, across) - ((across - 1) * 0.5f)) * row.Spacing.x, 0f, 0f);
                if (Vendor.ServerSpill(row.Product, row.Place.TransformPoint(spot)))
                {
                    left--;
                    empty = 0;
                }
                else
                {
                    empty++;
                }
            }
        }

        // On every change, not only at Complete: a host's own changes never report that.
        private void OnStockChanged(SyncListOperation operation, int index, byte previous, byte next, bool asServer) => ShowAll();

        private void ShowAll()
        {
            for (int i = 0; i < _rows.Length; i++)
            {
                if (_rows[i].Product < _stock.Count)
                {
                    Show(i, _stock[_rows[i].Product]);
                }
            }

            // FishNet keeps its own list of what to hide when a host is out of sight of the machine.
            if (TryGetComponent(out PlacedTileObject placed))
            {
                placed.RefreshHostVisibility();
            }
        }

        private bool TryGetProduct(int index, out Item product)
        {
            product = null;
            ItemObjectSo sold = Vendor.ProductAt(index);
            return sold != null && CommandResolver.TryResolveItemAsset(sold.PrefabAsset.Id, out product, out _);
        }

        /// <summary>
        /// One copy of <paramref name="product"/>, the <paramref name="index"/>th of its row, its underside on the shelf or its top
        /// at the rail. False if it has nothing to show.
        /// </summary>
        private static bool TryStand(Row row, Item product, int index, out ShelfGood good)
        {
            Transform copy = ItemMeshCopy.Make(product, row.Place, true);
            if (copy == null)
            {
                good = null;
                return false;
            }

            foreach (MeshRenderer renderer in copy.GetComponentsInChildren<MeshRenderer>())
            {
                // The machine is what is clicked and outlined, not its goods.
                renderer.renderingLayerMask |= SelectionRenderingLayers.ExcludeFromSelectionPick;
            }

            copy.localRotation = Quaternion.Euler(row.Turn);
            copy.localScale = Vector3.one * row.Size;
            Bounds bounds = ItemMeshCopy.BoundsOf(copy, Matrix4x4.TRS(Vector3.zero, copy.localRotation, copy.localScale));
            int across = Mathf.Max(1, row.Across);
            Vector3 spot = new(((index % across) - ((across - 1) * 0.5f)) * row.Spacing.x, 0f, -(index / across) * row.Spacing.y);
            float held = row.Hangs ? bounds.max.y : bounds.min.y;
            copy.localPosition = spot - new Vector3(bounds.center.x, held, bounds.center.z);
            good = new ShelfGood(copy.gameObject, spot, bounds.extents.x, row.Hangs, index + (row.Product * 7));
            return true;
        }
    }
}
