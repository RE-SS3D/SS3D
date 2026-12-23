using System;
using System.Collections.Generic;
using SS3D.Systems.Abilities;
using SS3D.UI.Shell.Hud;
using UnityEngine.UIElements;

namespace SS3D.UI.MainHud.Abilities
{
    /// <summary>
    /// The ability bar (<c>main-hud.md</c> §8a; UI bible <c>ability-bar</c>): one row of slots in the top-left corner,
    /// where /tg/ keeps its action buttons (owner, 2026-12-16), each a well with no line, the ability's icon, its key in
    /// the corner and its name under it while pointed at with Shift held (<see cref="ShowNames"/>). A switch
    /// (<see cref="IAbilitySwitch"/>) is green while on. What an ability opens sits in <see cref="Below"/>, under the bar.
    /// </summary>
    public sealed class AbilityBarView
    {
        public const string DockClass = "ability-dock";

        /// <summary>On the dock while examine (Shift) is held: the slot under the pointer shows its name.</summary>
        public const string NamesClass = "ability-dock--names";

        private readonly List<IAbilitySource> _drawn = new();
        private HudFrame _frame;
        private VisualElement _root;
        private VisualElement _below;
        private VisualElement _bar;

        /// <summary>A slot was clicked (0-based).</summary>
        public event Action<int> SlotClicked;

        public bool IsAttached => _root != null;

        public bool IsVisible => _root != null && _root.style.display == DisplayStyle.Flex;

        /// <summary>The dock's root, for automation.</summary>
        public VisualElement Root => _root;

        /// <summary>Where an ability's panel goes, under the bar.</summary>
        public VisualElement Below => _below;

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

            _bar = new VisualElement { name = "ability-bar", pickingMode = PickingMode.Ignore };
            _bar.AddToClassList("ability-bar");
            _below = new VisualElement { name = "ability-dock-below", pickingMode = PickingMode.Ignore };
            _below.AddToClassList("ability-dock__below");
            _root.Add(_bar);
            _root.Add(_below);
            _root.style.display = DisplayStyle.None;

            // Grows from its top-left corner at its HudSettings scale, and moves down off what it meets.
            _frame = HudFrame.Zone(layer, _root, HudElement.AbilityBar, HudPush.Down, HudFrame.Origin(0f, 0f));
            _frame.Footprint = _bar;
        }

        public void Detach()
        {
            _frame?.RemoveFromHierarchy();
            _frame = null;
            _root?.RemoveFromHierarchy();
            _root = null;
            _below = null;
            _bar = null;
            _drawn.Clear();
        }

        public void SetVisible(bool visible)
        {
            if (_root != null)
                _root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>
        /// Lets the slot under the pointer show its name, only while examine (Shift) is held, like the HUD slots' names
        /// (owner, 2026-12-16; <c>MainHudView.ShowSlotNames</c>).
        /// </summary>
        public void ShowNames(bool show) => _root?.EnableInClassList(NamesClass, show);

        /// <summary>
        /// Draws the slots from <paramref name="slots"/>: rebuilt when the abilities change, else only their state, so a
        /// slot under the pointer keeps its hover (and its name) when a click flips it.
        /// </summary>
        public void Render(AbilitySlotModel slots, Func<int, string> keyLabel)
        {
            if (_bar == null)
                return;

            if (!SameSources(slots))
            {
                _bar.Clear();
                _drawn.Clear();
                for (int i = 0; i < slots.Count; i++)
                {
                    _drawn.Add(slots.SourceAt(i));
                    _bar.Add(BuildSlot(i, slots.SourceAt(i)));
                }
            }

            for (int i = 0; i < _drawn.Count; i++)
                UpdateSlot(_bar[i], _drawn[i], keyLabel(i));
        }

        private bool SameSources(AbilitySlotModel slots)
        {
            if (slots.Count != _drawn.Count)
                return false;
            for (int i = 0; i < slots.Count; i++)
            {
                if (!ReferenceEquals(slots.SourceAt(i), _drawn[i]))
                    return false;
            }

            return true;
        }

        private VisualElement BuildSlot(int index, IAbilitySource source)
        {
            VisualElement slot = new() { name = $"ability-slot-{index + 1}", pickingMode = PickingMode.Position };
            slot.AddToClassList("ability-slot");
            slot.EnableInClassList("ability-slot--next", index > 0);
            slot.EnableInClassList("ability-slot--switch", source is IAbilitySwitch);

            VisualElement well = new() { pickingMode = PickingMode.Ignore };
            well.AddToClassList("ability-slot__well");
            VisualElement icon = new() { pickingMode = PickingMode.Ignore };
            icon.AddToClassList("ability-slot__icon");
            AbilityDefinition definition = source.Definition;
            if (definition != null && definition.Icon != null)
                icon.style.backgroundImage = new StyleBackground(definition.Icon);
            else if (definition != null && definition.Sprite != null)
                icon.style.backgroundImage = new StyleBackground(definition.Sprite);
            well.Add(icon);
            slot.Add(well);

            Label keyLabel = new() { pickingMode = PickingMode.Ignore };
            keyLabel.AddToClassList("ability-slot__key");
            slot.Add(keyLabel);

            VisualElement tip = new() { pickingMode = PickingMode.Ignore };
            tip.AddToClassList("ability-slot__tip");
            tip.AddToClassList(HudFrame.FootprintIgnoreClass);
            VisualElement chip = new() { pickingMode = PickingMode.Ignore };
            chip.AddToClassList("ability-slot__tipchip");
            Label name = new() { pickingMode = PickingMode.Ignore };
            name.AddToClassList("ability-slot__tipname");
            chip.Add(name);
            tip.Add(chip);
            slot.Add(tip);

            slot.RegisterCallback<ClickEvent>(_ => SlotClicked?.Invoke(index));
            return slot;
        }

        private static void UpdateSlot(VisualElement slot, IAbilitySource source, string key)
        {
            slot.EnableInClassList("ability-slot--on", source.IsActive);
            slot.EnableInClassList("ability-slot--locked", source.IsLocked);
            slot.Q<Label>(className: "ability-slot__key").text = key;
            slot.Q<Label>(className: "ability-slot__tipname").text = TipText(source);
        }

        /// <summary>The hover name; a switch's says whether it is on, a stepped ability's which step it is at.</summary>
        private static string TipText(IAbilitySource source)
        {
            string name = source.Definition != null ? source.Definition.DisplayName : string.Empty;
            if (source is IAbilityStateLabel stepped)
                return name + ": " + stepped.StateLabel;
            if (source is not IAbilitySwitch)
                return name;

            return name + (source.IsActive ? " On" : " Off");
        }
    }
}
