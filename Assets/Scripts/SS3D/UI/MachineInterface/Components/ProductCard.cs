using SS3D.Systems.Economy;
using System;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Components
{
    /// <summary>
    /// One thing a vending machine sells, in its own compartment: a lit niche its icon fills, and a plate at its foot with the
    /// name, the price and how many are left. Click to vend it.
    /// </summary>
    [UxmlElement]
    public partial class ProductCard : VisualElement
    {
        private const int VendPulseIntervalMs = 450;

        /// <summary>The niche's height (ProductCard.uss).</summary>
        private const int IconSize = 120;

        public event Action<int> Clicked;

        private readonly InventorySlot _slot;
        private readonly VisualElement _vendOverlay;
        private readonly VisualElement _vendDot;
        private readonly OneLineLabel _nameLabel;
        private readonly Label _qtyLabel;
        private readonly Label _priceLabel;
        private int _productIndex = -1;
        private IVisualElementScheduledItem _vendPulse;
        private bool _vendPulseVisible = true;

        public ProductCard()
        {
            AddToClassList("product-card");

            _slot = new InventorySlot { Unknown = true, Size = IconSize };

            _vendOverlay = new VisualElement();
            _vendOverlay.AddToClassList("product-card__vend-overlay");
            _vendDot = new VisualElement();
            _vendDot.AddToClassList("product-card__vend-dot");
            _vendOverlay.Add(_vendDot);
            _vendOverlay.style.display = DisplayStyle.None;

            _nameLabel = new OneLineLabel();
            _nameLabel.AddToClassList("product-card__name");

            _priceLabel = new Label();
            _priceLabel.AddToClassList("product-card__price");

            _qtyLabel = new Label();
            _qtyLabel.AddToClassList("product-card__qty");

            VisualElement labels = new();
            labels.AddToClassList("product-card__labels");
            labels.Add(_priceLabel);
            labels.Add(_qtyLabel);

            VisualElement plate = new();
            plate.AddToClassList("product-card__plate");
            plate.Add(_nameLabel);
            plate.Add(labels);

            VisualElement niche = new();
            niche.AddToClassList("product-card__niche");
            niche.Add(_slot);

            Add(niche);
            Add(plate);
            Add(_vendOverlay);

            RegisterCallback<ClickEvent>(OnClick);
            RegisterCallback<DetachFromPanelEvent>(_ => StopVendPulse());
        }

        public void SetProduct(VendingProductViewData product, bool vending)
        {
            _productIndex = product.Index;
            _nameLabel.Text = product.Name;
            _qtyLabel.text = $"×{product.Stock}";
            _priceLabel.text = product.Stock <= 0 ? "Sold out" : product.Price > 0 ? $"{product.Price} cr" : "Free";
            EnableInClassList("product-card--premium", product.Tier == VendorTier.Premium);
            EnableInClassList("product-card--contraband", product.Tier == VendorTier.Contraband);
            EnableInClassList("product-card--unaffordable", !product.Affordable);
            MachineItemIcons.Apply(_slot, product.ItemId);

            EnableInClassList("product-card--disabled", !product.CanSelect);
            EnableInClassList("product-card--vending", vending);
            EnableInClassList("product-card--out-of-stock", product.Stock <= 0);

            _vendOverlay.style.display = vending ? DisplayStyle.Flex : DisplayStyle.None;

            if (vending)
            {
                StartVendPulse();
            }
            else
            {
                StopVendPulse();
            }
        }

        private void StartVendPulse()
        {
            if (_vendPulse != null)
            {
                return;
            }

            _vendPulseVisible = true;
            _vendDot.style.opacity = 1f;
            _vendPulse = _vendDot.schedule.Execute(ToggleVendPulse).Every(VendPulseIntervalMs);
        }

        private void StopVendPulse()
        {
            _vendPulse?.Pause();
            _vendPulse = null;
            _vendDot.style.opacity = 1f;
        }

        private void ToggleVendPulse()
        {
            _vendPulseVisible = !_vendPulseVisible;
            _vendDot.style.opacity = _vendPulseVisible ? 1f : 0.35f;
        }

        private void OnClick(ClickEvent evt)
        {
            if (_productIndex < 0 || ClassListContains("product-card--disabled"))
            {
                return;
            }

            Clicked?.Invoke(_productIndex);
            evt.StopPropagation();
        }
    }
}
