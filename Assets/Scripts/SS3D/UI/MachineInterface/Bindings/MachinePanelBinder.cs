using System;
using System.Collections.Generic;
using SS3D.Systems.Furniture.TrashRoom;
using SS3D.UI.MachineInterface.Components;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Bindings
{
    /// <summary>
    /// The plain console's rows. A refresh comes every tick, so rows are built again only when their buttons change; a press
    /// under way would be lost with its button.
    /// </summary>
    public sealed class MachinePanelBinder : IMachineInterfaceBinder
    {
        private readonly DiegeticDeviceShell _shell;
        private readonly DeviceIdentityBlock _identity;
        private readonly DeviceFooter _footer;
        private readonly Label _status;
        private readonly VisualElement _list;
        private readonly List<RowView> _rows = new();

        public MachinePanelBinder(VisualElement root)
        {
            _shell = root.Q<DiegeticDeviceShell>("device-shell") ?? root.Q<DiegeticDeviceShell>();
            VisualElement queryRoot = _shell?.ScreenContent ?? root;
            _identity = queryRoot.Q<DeviceIdentityBlock>("identity");
            _footer = queryRoot.Q<DeviceFooter>("footer");
            _status = queryRoot.Q<Label>("panel-status");
            _list = queryRoot.Q<VisualElement>("panel-rows");
            if (_shell != null)
            {
                _shell.CloseClicked += HandleCloseRequested;
            }
        }

        public event Action CloseRequested;

        // The rows only send actions.
        public event Action<byte, bool> BoolControlChanged
        {
            add { }
            remove { }
        }

        public event Action<byte, float> NumericControlChanged
        {
            add { }
            remove { }
        }

        public event Action<byte, int> ActionControlChanged;

        public void Bind(IMachineInterfaceViewModel viewModel)
        {
            if (viewModel is not MachinePanelInterfaceViewModel model)
            {
                return;
            }

            if (_shell != null)
            {
                _shell.PowerOk = true;
                _shell.ModelLabel = model.Model;
            }

            if (_identity != null)
            {
                _identity.Title = model.Title;
                _identity.Subtitle = model.Purpose;
            }

            if (_footer != null)
            {
                _footer.Text = $"SS3D Logistics — {model.Purpose}";
            }

            if (_status != null)
            {
                _status.text = model.Status;
            }

            if (_list == null)
            {
                return;
            }

            for (int i = 0; i < model.Rows.Length; i++)
            {
                if (i == _rows.Count)
                {
                    RowView added = new(Press);
                    _rows.Add(added);
                    _list.Add(added.Root);
                }

                _rows[i].Show(model.Rows[i]);
            }

            for (int i = _rows.Count - 1; i >= model.Rows.Length; i--)
            {
                _rows[i].Root.RemoveFromHierarchy();
                _rows.RemoveAt(i);
            }
        }

        public void Disconnect()
        {
            if (_shell != null)
            {
                _shell.CloseClicked -= HandleCloseRequested;
            }
        }

        private void Press(int action) => ActionControlChanged?.Invoke(MachineInterfaceControlIds.Panel.Press, action);

        private void HandleCloseRequested() => CloseRequested?.Invoke();

        private sealed class RowView
        {
            private readonly Action<int> _press;
            private readonly Label _label = new();
            private readonly Label _value = new();
            private readonly VisualElement _buttons = new();
            private PanelButton[] _shown = Array.Empty<PanelButton>();

            public RowView(Action<int> press)
            {
                _press = press;
                Root.AddToClassList("machine-panel-row");
                _label.AddToClassList("machine-panel-row__label");
                _label.AddToClassList("font-body");
                _value.AddToClassList("machine-panel-row__value");
                _value.AddToClassList("font-terminal");
                _buttons.AddToClassList("machine-panel-row__buttons");
                Root.Add(_label);
                Root.Add(_value);
                Root.Add(_buttons);
            }

            public VisualElement Root { get; } = new();

            public void Show(in PanelRow row)
            {
                _label.text = row.Label;
                _value.text = row.Value;
                if (SameButtons(row.Buttons))
                {
                    return;
                }

                _shown = row.Buttons;
                _buttons.Clear();
                foreach (PanelButton shown in _shown)
                {
                    int action = shown.Action;
                    SteelButton button = new() { Text = shown.Text };
                    button.AddToClassList("machine-panel-row__button");
                    button.Clicked += () => _press(action);
                    _buttons.Add(button);
                }
            }

            private bool SameButtons(PanelButton[] buttons)
            {
                if (buttons.Length != _shown.Length)
                {
                    return false;
                }

                for (int i = 0; i < buttons.Length; i++)
                {
                    if (buttons[i].Text != _shown[i].Text || buttons[i].Action != _shown[i].Action)
                    {
                        return false;
                    }
                }

                return true;
            }
        }
    }
}
