using System;
using System.Collections.Generic;
using SS3D.Systems.Furniture.Disposal;
using SS3D.UI.MachineInterface.Components;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Bindings
{
    public sealed class DestinationTaggerBinder : IMachineInterfaceBinder
    {
        private const string SelectedClass = "tagger-destination--selected";

        public event Action CloseRequested;

        // The list only sends actions.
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

        private readonly DiegeticDeviceShell _shell;
        private readonly DeviceIdentityBlock _identity;
        private readonly Label _current;
        private readonly List<Button> _buttons = new();

        public DestinationTaggerBinder(VisualElement root)
        {
            _shell = root.Q<DiegeticDeviceShell>("device-shell") ?? root.Q<DiegeticDeviceShell>();
            VisualElement queryRoot = _shell?.ScreenContent ?? root;

            _identity = queryRoot.Q<DeviceIdentityBlock>("identity");
            _current = queryRoot.Q<Label>("current-value");
            VisualElement list = queryRoot.Q<VisualElement>("destination-list");

            if (_shell != null)
            {
                _shell.CloseClicked += HandleCloseRequested;
                _shell.UnpoweredText = "No power";
            }

            for (int i = 1; list != null && i < DisposalDestinations.Count; i++)
            {
                int destination = i;
                Button button = new(() => ActionControlChanged?.Invoke(MachineInterfaceControlIds.Tagger.Destination, destination))
                {
                    text = DisposalDestinations.NameOf((DisposalDestination)i),
                };
                button.AddToClassList("tagger-destination");
                button.AddToClassList("font-body");
                list.Add(button);
                _buttons.Add(button);
            }
        }

        public void Bind(IMachineInterfaceViewModel viewModel)
        {
            if (viewModel is not DestinationTaggerInterfaceViewModel model)
            {
                return;
            }

            if (_shell != null)
            {
                _shell.ModelLabel = model.ModelLabel;
                _shell.PowerOk = true;
            }

            if (_identity != null)
            {
                _identity.Title = model.Title;
                _identity.Subtitle = "Parcel tagger";
            }

            if (_current != null)
            {
                _current.text = DisposalDestinations.NameOf(model.Destination);
            }

            for (int i = 0; i < _buttons.Count; i++)
            {
                _buttons[i].EnableInClassList(SelectedClass, i + 1 == (int)model.Destination);
            }
        }

        public void Disconnect()
        {
            if (_shell != null)
            {
                _shell.CloseClicked -= HandleCloseRequested;
            }
        }

        private void HandleCloseRequested() => CloseRequested?.Invoke();
    }
}
