using SS3D.Systems.Economy;
using System;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Components
{
    /// <summary>One thing a vending machine sells: its icon, name, price and remaining stock. Click to vend it.</summary>
    [UxmlElement]
    public partial class ProductCard : VisualElement
    {
        private const int VendPulseIntervalMs = 450;

        private const int IconSize = 80;

        public event Action<int> Clicked;

        private readonly InventorySlot _slot;
        private readonly VisualElement _lockBadge;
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

            VisualElement slotWrap = new();
            slotWrap.AddToClassList("product-card__slot-wrap");

            _slot = new InventorySlot { Unknown = true, Size = IconSize };
            slotWrap.Add(_slot);

            _lockBadge = new VisualElement();
            _lockBadge.AddToClassList("product-card__lock-badge");
            VisualElement lockGlyph = new();
            lockGlyph.AddToClassList("product-card__lock-glyph");
            _lockBadge.Add(lockGlyph);
            _lockBadge.style.display = DisplayStyle.None;
            slotWrap.Add(_lockBadge);

            _vendOverlay = new VisualElement();
            _vendOverlay.AddToClassList("product-card__vend-overlay");
            _vendDot = new VisualElement();
            _vendDot.AddToClassList("product-card__vend-dot");
            _vendOverlay.Add(_vendDot);
            _vendOverlay.style.display = DisplayStyle.None;
            slotWrap.Add(_vendOverlay);

            _nameLabel = new OneLineLabel();
            _nameLabel.AddToClassList("product-card__name");

            VisualElement footer = new();
            footer.AddToClassList("product-card__footer");

            _priceLabel = new Label();
            _priceLabel.AddToClassList("product-card__price");
            footer.Add(_priceLabel);

            _qtyLabel = new Label();
            _qtyLabel.AddToClassList("product-card__qty");
            footer.Add(_qtyLabel);

            Add(slotWrap);
            Add(_nameLabel);
            Add(footer);

            RegisterCallback<ClickEvent>(OnClick);
            RegisterCallback<DetachFromPanelEvent>(_ => StopVendPulse());
        }

        public void SetProduct(VendingProductViewData product, bool vending)
        {
            _productIndex = product.Index;
            _nameLabel.Text = product.Name;
            _qtyLabel.text = $"×{product.Stock}";
            _priceLabel.text = product.Price > 0 ? $"{product.Price} cr" : "Free";
            EnableInClassList("product-card--premium", product.Tier == VendorTier.Premium);
            EnableInClassList("product-card--contraband", product.Tier == VendorTier.Contraband);
            EnableInClassList("product-card--unaffordable", !product.Affordable);
            MachineItemIcons.Apply(_slot, product.ItemId);

            EnableInClassList("product-card--disabled", !product.CanSelect);
            EnableInClassList("product-card--vending", vending);
            EnableInClassList("product-card--locked", product.Locked);
            EnableInClassList("product-card--out-of-stock", product.Stock <= 0);

            _lockBadge.style.display = product.Locked ? DisplayStyle.Flex : DisplayStyle.None;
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
