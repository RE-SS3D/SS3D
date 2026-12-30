using SS3D.UI.MachineInterface;
using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Components
{
    /// <summary>What a vending machine sells, in rows of three compartments. There are always two rows, and the last is filled up with empty ones.</summary>
    [UxmlElement]
    public partial class ProductGrid : VisualElement
    {
        /// <summary>Compartments in a row. ProductCard.uss gives each its share of the width.</summary>
        internal const int Columns = 3;

        /// <summary>A machine with little to sell still has a case as tall as its control panel.</summary>
        private const int FewestRows = 2;

        public event Action<int> ProductSelected;

        private readonly VisualElement _grid;
        private readonly List<(int Index, string Name, int Stock, int Price, bool Affordable, bool Locked, bool CanSelect)>
            _lastSignature = new();
        private bool _hasRendered;
        private int _lastVendingProductIndex = -1;

        public ProductGrid()
        {
            AddToClassList("product-grid");
            _grid = new VisualElement();
            _grid.AddToClassList("product-grid__items");
            Add(_grid);
        }

        public void SetProducts(IReadOnlyList<VendingProductViewData> products, int vendingProductIndex)
        {
            // The network layer refreshes this snapshot on every electricity tick (5x/sec), far more often
            // than the tray actually changes. Rebuilding every card from scratch on each refresh replaces the
            // clicked button mid-gesture, dropping the click. Skip the rebuild entirely when nothing changed.
            if (_hasRendered && !HasChanged(products, vendingProductIndex))
            {
                return;
            }

            RecordSignature(products, vendingProductIndex);
            _hasRendered = true;

            _grid.Clear();

            if (products == null)
            {
                return;
            }

            for (int i = 0; i < products.Count; i++)
            {
                VendingProductViewData product = products[i];
                ProductCard card = new();
                card.Clicked += index => ProductSelected?.Invoke(index);
                _grid.Add(card);
                card.SetProduct(product, vendingProductIndex == product.Index);
            }

            for (int i = products.Count; i < Columns * FewestRows || i % Columns != 0; i++)
            {
                VisualElement blank = new();
                blank.AddToClassList("product-card");
                blank.AddToClassList("product-card--blank");
                _grid.Add(blank);
            }
        }

        private bool HasChanged(IReadOnlyList<VendingProductViewData> products, int vendingProductIndex)
        {
            int count = products?.Count ?? 0;
            if (vendingProductIndex != _lastVendingProductIndex || count != _lastSignature.Count)
            {
                return true;
            }

            for (int i = 0; i < count; i++)
            {
                VendingProductViewData product = products[i];
                if (_lastSignature[i] != Signature(product))
                {
                    return true;
                }
            }

            return false;
        }

        private void RecordSignature(IReadOnlyList<VendingProductViewData> products, int vendingProductIndex)
        {
            _lastSignature.Clear();
            _lastVendingProductIndex = vendingProductIndex;

            if (products == null)
            {
                return;
            }

            for (int i = 0; i < products.Count; i++)
            {
                _lastSignature.Add(Signature(products[i]));
            }
        }

        /// <summary>Everything a card shows: a change to any of it redraws the grid.</summary>
        private static (int Index, string Name, int Stock, int Price, bool Affordable, bool Locked, bool CanSelect) Signature(
            VendingProductViewData product) =>
            (product.Index, product.Name, product.Stock, product.Price, product.Affordable, product.Locked, product.CanSelect);
    }
}
