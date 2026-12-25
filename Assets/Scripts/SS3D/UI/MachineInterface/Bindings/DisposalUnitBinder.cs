using System;
using SS3D.UI.MachineInterface.Components;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Bindings
{
    public sealed class DisposalUnitBinder : IMachineInterfaceBinder
    {
        public event Action CloseRequested;

        public event Action<byte, bool> BoolControlChanged;

        public event Action<byte, float> NumericControlChanged;

        public event Action<byte, int> ActionControlChanged;

        private readonly DiegeticDeviceShell _shell;
        private readonly DeviceIdentityBlock _identity;
        private readonly GlanceableStatusChip _statusChip;
        private readonly Label _pressureValue;
        private readonly VisualElement _pressureFill;
        private readonly Label _contentsValue;
        private readonly ToggleSwitch _handle;
        private readonly ToggleSwitch _pump;
        private readonly SteelButton _eject;

        public DisposalUnitBinder(VisualElement root)
        {
            _shell = root.Q<DiegeticDeviceShell>("device-shell") ?? root.Q<DiegeticDeviceShell>();
            VisualElement queryRoot = _shell?.ScreenContent ?? root;

            _identity = queryRoot.Q<DeviceIdentityBlock>("identity");
            _statusChip = queryRoot.Q<GlanceableStatusChip>("status-chip");
            _pressureValue = queryRoot.Q<Label>("pressure-value");
            _pressureFill = queryRoot.Q<VisualElement>("pressure-fill");
            _contentsValue = queryRoot.Q<Label>("contents-value");
            _handle = queryRoot.Q<ToggleSwitch>("handle-toggle");
            _pump = queryRoot.Q<ToggleSwitch>("pump-toggle");
            _eject = queryRoot.Q<SteelButton>("eject-button");

            if (_shell != null)
            {
                _shell.CloseClicked += HandleCloseRequested;
                _shell.UnpoweredText = "No power";
            }

            if (_handle != null)
            {
                _handle.ValueChanged += HandleHandleChanged;
            }

            if (_pump != null)
            {
                _pump.ValueChanged += HandlePumpChanged;
            }

            if (_eject != null)
            {
                _eject.Clicked += HandleEjectClicked;
            }
        }

        public void Bind(IMachineInterfaceViewModel viewModel)
        {
            if (viewModel is not DisposalUnitInterfaceViewModel model)
            {
                return;
            }

            if (_shell != null)
            {
                _shell.ModelLabel = model.ModelLabel;
                // Without power the whole screen goes dark instead (MachineInterfaceBehaviour.ScreenPowered).
                _shell.PowerOk = true;
            }

            if (_identity != null)
            {
                _identity.Title = model.Title;
                _identity.Subtitle = model.Subtitle;
            }

            _statusChip?.SetContent(model.StatusHeadline, model.StatusBadgeText, model.StatusTone, model.StatusSubline);

            if (_pressureValue != null)
            {
                _pressureValue.text = $"{model.PressurePercent}%";
                StatusToneUtility.ApplyTone(_pressureValue, model.PressureTone);
            }

            if (_pressureFill != null)
            {
                _pressureFill.style.width = Length.Percent(model.PressurePercent);
                _pressureFill.EnableInClassList("disposal-gauge__fill--ready", model.PressurePercent >= 100);
            }

            if (_contentsValue != null)
            {
                _contentsValue.text = model.ContentsText;
            }

            if (_handle != null)
            {
                _handle.IsOn = model.HandleDown;
                _handle.Locked = model.HandleLocked;
            }

            if (_pump != null)
            {
                _pump.IsOn = model.PumpOn;
                _pump.Locked = model.PumpLocked;
            }

            if (_eject != null)
            {
                _eject.Disabled = !model.Loaded;
            }
        }

        public void Disconnect()
        {
            if (_shell != null)
            {
                _shell.CloseClicked -= HandleCloseRequested;
            }

            if (_handle != null)
            {
                _handle.ValueChanged -= HandleHandleChanged;
            }

            if (_pump != null)
            {
                _pump.ValueChanged -= HandlePumpChanged;
            }

            if (_eject != null)
            {
                _eject.Clicked -= HandleEjectClicked;
            }
        }

        private void HandleCloseRequested() => CloseRequested?.Invoke();

        private void HandleHandleChanged(bool value) =>
            BoolControlChanged?.Invoke(MachineInterfaceControlIds.Disposal.Handle, value);

        private void HandlePumpChanged(bool value) =>
            BoolControlChanged?.Invoke(MachineInterfaceControlIds.Disposal.Pump, value);

        private void HandleEjectClicked() =>
            ActionControlChanged?.Invoke(MachineInterfaceControlIds.Disposal.Eject, 0);
    }
}
