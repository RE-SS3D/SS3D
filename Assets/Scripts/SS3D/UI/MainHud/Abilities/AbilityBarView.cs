using System;
using SS3D.Systems.Abilities;
using UnityEngine.UIElements;

namespace SS3D.UI.MainHud.Abilities
{
    /// <summary>
    /// The ability bar (<c>main-hud.md</c> §8a; UI bible <c>ability-bar</c>): one row of slots bottom-centre, each the
    /// hands strip's well with the ability's icon, its key in the corner and its name on hover. What an ability opens
    /// sits in <see cref="Above"/>, directly over the bar.
    /// </summary>
    public sealed class AbilityBarView
    {
        public const string DockClass = "ability-dock";

        private VisualElement _root;
        private VisualElement _above;
        private VisualElement _bar;

        /// <summary>A slot was clicked (0-based).</summary>
        public event Action<int> SlotClicked;

        public bool IsAttached => _root != null;

        public bool IsVisible => _root != null && _root.style.display == DisplayStyle.Flex;

        /// <summary>The dock's root, for automation.</summary>
        public VisualElement Root => _root;

        /// <summary>Where an ability's panel goes, above the bar.</summary>
        public VisualElement Above => _above;

        public int SlotCount => _bar?.childCount ?? 0;

        public void Attach(VisualElement layer, AbilityBarAssetCatalog catalog)
        {
            if (_root != null)
                return;

            _root = new VisualElement { name = "ability-dock", pickingMode = PickingMode.Ignore };
            _root.AddToClassList(DockClass);
            if (catalog != null)
            {
                if (catalog.UiTokens != null) _root.styleSheets.Add(catalog.UiTokens);
                if (catalog.Style != null) _root.styleSheets.Add(catalog.Style);
            }

            _above = new VisualElement { name = "ability-dock-above", pickingMode = PickingMode.Ignore };
            _above.AddToClassList("ability-dock__above");
            _bar = new VisualElement { name = "ability-bar", pickingMode = PickingMode.Ignore };
            _bar.AddToClassList("ability-bar");
            _root.Add(_above);
            _root.Add(_bar);
            _root.style.display = DisplayStyle.None;
            layer.Add(_root);
        }

        public void Detach()
        {
            _root?.RemoveFromHierarchy();
            _root = null;
            _above = null;
            _bar = null;
        }

        public void SetVisible(bool visible)
        {
            if (_root != null)
                _root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>The living's bar sits above the hands strip; a ghost's where the strip would be.</summary>
        public void SetLiving(bool living) => _root?.EnableInClassList("ability-dock--living", living);

        /// <summary>Whether a slot under the pointer shows its ability's name.</summary>
        public void ShowNames(bool show) => _root?.EnableInClassList("ability-dock--names", show);

        /// <summary>Redraws the slots from <paramref name="slots"/>.</summary>
        public void Render(AbilitySlotModel slots, Func<int, string> keyLabel)
        {
            if (_bar == null)
                return;

            _bar.Clear();
            for (int i = 0; i < slots.Count; i++)
                _bar.Add(BuildSlot(i, slots.SourceAt(i), keyLabel(i)));
        }

        private VisualElement BuildSlot(int index, IAbilitySource source, string key)
        {
            VisualElement slot = new() { name = $"ability-slot-{index + 1}", pickingMode = PickingMode.Position };
            slot.AddToClassList("ability-slot");
            slot.EnableInClassList("ability-slot--next", index > 0);
            slot.EnableInClassList("ability-slot--on", source.IsActive);
            slot.EnableInClassList("ability-slot--locked", source.IsLocked);

            VisualElement well = new() { pickingMode = PickingMode.Ignore };
            well.AddToClassList("ability-slot__well");
            VisualElement icon = new() { pickingMode = PickingMode.Ignore };
            icon.AddToClassList("ability-slot__icon");
            if (source.Definition != null && source.Definition.Icon != null)
                icon.style.backgroundImage = new StyleBackground(source.Definition.Icon);
            else if (source.Definition != null && source.Definition.Sprite != null)
                icon.style.backgroundImage = new StyleBackground(source.Definition.Sprite);
            well.Add(icon);
            slot.Add(well);

            Label keyLabel = new(key) { pickingMode = PickingMode.Ignore };
            keyLabel.AddToClassList("ability-slot__key");
            slot.Add(keyLabel);

            VisualElement tip = new() { pickingMode = PickingMode.Ignore };
            tip.AddToClassList("ability-slot__tip");
            VisualElement chip = new() { pickingMode = PickingMode.Ignore };
            chip.AddToClassList("ability-slot__tipchip");
            chip.Add(new Label(source.Definition != null ? source.Definition.DisplayName : string.Empty) { pickingMode = PickingMode.Ignore });
            tip.Add(chip);
            slot.Add(tip);

            slot.RegisterCallback<ClickEvent>(_ => SlotClicked?.Invoke(index));
            return slot;
        }
    }
}
