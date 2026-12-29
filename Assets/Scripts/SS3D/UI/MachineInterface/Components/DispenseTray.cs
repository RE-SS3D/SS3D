using SS3D.UI.MachineInterface;
using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Components
{
    /// <summary>
    /// What a vending machine has dispensed and not yet handed out, each with a Take button. It always has room for a full
    /// tray, so the window keeps its size as things come and go.
    /// </summary>
    [UxmlElement]
    public partial class DispenseTray : VisualElement
    {
        private const int IconSize = 32;

        public event Action<int> TakeRequested;

        private readonly VisualElement _items;
        private readonly Label _empty;
        private readonly List<(int TrayIndex, string Name)> _lastSignature = new();
        private bool _hasRendered;

        public DispenseTray()
        {
            AddToClassList("dispense-tray");

            VisualElement header = new();
            header.AddToClassList("dispense-tray__header");

            VisualElement icon = new();
            icon.AddToClassList("dispense-tray__icon");
            Label title = new("Tray");
            title.AddToClassList("dispense-tray__title");
            _empty = new Label("Empty");
            _empty.AddToClassList("dispense-tray__empty");

            header.Add(icon);
            header.Add(title);
            header.Add(_empty);

            _items = new VisualElement();
            _items.AddToClassList("dispense-tray__items");

            Add(header);
            Add(_items);
        }

        public void SetTrayItems(IReadOnlyList<VendingTrayItemViewData> items)
        {
            // The network layer refreshes this snapshot on every electricity tick (5x/sec), far more often
            // than the tray actually changes. Rebuilding every row from scratch on each refresh replaces the
            // clicked "Take" button mid-gesture, dropping the click. Skip the rebuild when nothing changed.
            if (_hasRendered && !HasChanged(items))
            {
                return;
            }

            RecordSignature(items);
            _hasRendered = true;

            _items.Clear();

            int count = items?.Count ?? 0;
            _empty.style.display = count == 0 ? DisplayStyle.Flex : DisplayStyle.None;

            for (int i = 0; i < count; i++)
            {
                VendingTrayItemViewData item = items[i];
                VisualElement row = new();
                row.AddToClassList("dispense-tray__row");

                InventorySlot slot = new() { Unknown = true, Size = IconSize };
                MachineItemIcons.Apply(slot, item.ItemId);
                OneLineLabel name = new() { Text = item.Name };
                name.AddToClassList("dispense-tray__item-name");

                SteelButton takeButton = new() { Text = "Take" };
                takeButton.AddToClassList("dispense-tray__take");
                int trayIndex = item.TrayIndex;
                takeButton.Clicked += () => TakeRequested?.Invoke(trayIndex);

                row.Add(slot);
                row.Add(name);
                row.Add(takeButton);
                _items.Add(row);
            }

            for (int i = count; i < VendingInterfaceSnapshot.MaxTrayItems; i++)
            {
                VisualElement free = new();
                free.AddToClassList("dispense-tray__row");
                free.AddToClassList("dispense-tray__row--free");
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
                (int TrayIndex, string Name) previous = _lastSignature[i];

                if (previous.TrayIndex != item.TrayIndex || previous.Name != item.Name)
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
                _lastSignature.Add((item.TrayIndex, item.Name));
            }
        }
    }
}
