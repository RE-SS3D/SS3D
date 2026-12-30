using SS3D.UI.MachineInterface;
using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Components
{
    /// <summary>
    /// What a vending machine has sold and nobody has taken yet, inside it or on the floor, each a tile its icon fills: click it to
    /// take it. It always has room for a full tray, so the window keeps its size as things come and go.
    /// </summary>
    [UxmlElement]
    public partial class DispenseTray : VisualElement
    {
        /// <summary>What a tile leaves over its name (DispenseTray.uss).</summary>
        private const int IconSize = 76;

        /// <summary>The id of what was clicked.</summary>
        public event Action<int> TakeRequested;

        private readonly VisualElement _items;
        private readonly List<(int Id, string Name)> _lastSignature = new();
        private bool _hasRendered;

        public DispenseTray()
        {
            AddToClassList("dispense-tray");

            VisualElement header = new();
            header.AddToClassList("dispense-tray__header");

            VisualElement icon = new();
            icon.AddToClassList("dispense-tray__icon");
            Label title = new("Ready to take");
            title.AddToClassList("dispense-tray__title");

            header.Add(icon);
            header.Add(title);

            _items = new VisualElement();
            _items.AddToClassList("dispense-tray__items");

            Add(header);
            Add(_items);
        }

        public void SetTrayItems(IReadOnlyList<VendingTrayItemViewData> items)
        {
            // The network layer refreshes this snapshot on every electricity tick (5x/sec), far more often
            // than the tray actually changes. Rebuilding every tile from scratch on each refresh replaces the
            // clicked tile mid-gesture, dropping the click. Skip the rebuild when nothing changed.
            if (_hasRendered && !HasChanged(items))
            {
                return;
            }

            RecordSignature(items);
            _hasRendered = true;

            _items.Clear();

            int count = items?.Count ?? 0;

            for (int i = 0; i < count; i++)
            {
                VendingTrayItemViewData item = items[i];
                VisualElement tile = new();
                tile.AddToClassList("dispense-tray__item");

                InventorySlot slot = new() { Unknown = true, Size = IconSize };
                MachineItemIcons.Apply(slot, item.ItemId);
                OneLineLabel name = new() { Text = item.Name };
                name.AddToClassList("dispense-tray__item-name");

                VisualElement hand = new();
                hand.AddToClassList("dispense-tray__hand");

                int id = item.Id;
                tile.RegisterCallback<ClickEvent>(evt =>
                {
                    TakeRequested?.Invoke(id);
                    evt.StopPropagation();
                });

                tile.Add(slot);
                tile.Add(name);
                tile.Add(hand);
                _items.Add(tile);
            }

            for (int i = count; i < VendingInterfaceSnapshot.MaxTrayItems; i++)
            {
                VisualElement free = new();
                free.AddToClassList("dispense-tray__item");
                free.AddToClassList("dispense-tray__item--free");
                _items.Add(free);
            }
        }

        private bool HasChanged(IReadOnlyList<VendingTrayItemViewData> items)
        {
            int count = items?.Count ?? 0;
            if (count != _lastSignature.Count)
            {
                return true;
            }

            for (int i = 0; i < count; i++)
            {
                VendingTrayItemViewData item = items[i];
                (int Id, string Name) previous = _lastSignature[i];

                if (previous.Id != item.Id || previous.Name != item.Name)
                {
                    return true;
                }
            }

            return false;
        }

        private void RecordSignature(IReadOnlyList<VendingTrayItemViewData> items)
        {
            _lastSignature.Clear();

            if (items == null)
            {
                return;
            }

            for (int i = 0; i < items.Count; i++)
            {
                VendingTrayItemViewData item = items[i];
                _lastSignature.Add((item.Id, item.Name));
            }
        }
    }
}
