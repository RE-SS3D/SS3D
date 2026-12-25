using System;
using SS3D.UI.MachineInterface.Components;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Bindings
{
    public sealed class CanisterInterfaceBinder : IMachineInterfaceBinder
    {
        public event Action CloseRequested;

        public event Action<byte, bool> BoolControlChanged;

        public event Action<byte, float> NumericControlChanged;

        public event Action<byte, int> ActionControlChanged;

        private readonly DiegeticDeviceShell _shell;
        private readonly ConnectionStatusRow _connectionRow;
        private readonly DeviceIdentityBlock _identity;
        private readonly GlanceableStatusChip _statusChip;
        private readonly PressureFlowReadout _pressureReadout;
        private readonly Label _flowStatusValue;
        private readonly Label _contentsValue;
        private readonly ToggleSwitch _valveToggle;
        private readonly Label _lockedHint;
        private readonly NumericStepper _releaseStepper;
        private readonly DeviceFooter _footer;

        public CanisterInterfaceBinder(VisualElement root)
        {
            _shell = root.Q<DiegeticDeviceShell>("device-shell") ?? root.Q<DiegeticDeviceShell>();
            VisualElement queryRoot = _shell?.ScreenContent ?? root;

            _connectionRow = queryRoot.Q<ConnectionStatusRow>("connection-row");
            _identity = queryRoot.Q<DeviceIdentityBlock>("identity");
            _statusChip = queryRoot.Q<GlanceableStatusChip>("status-chip");
            _pressureReadout = queryRoot.Q<PressureFlowReadout>("pressure-readout");
            _flowStatusValue = queryRoot.Q<Label>("flow-status-value");
            _contentsValue = queryRoot.Q<Label>("contents-value");
            _valveToggle = queryRoot.Q<ToggleSwitch>("valve-toggle");
            _lockedHint = queryRoot.Q<Label>("release-locked-hint");
            _releaseStepper = queryRoot.Q<NumericStepper>("release-stepper");
            _footer = queryRoot.Q<DeviceFooter>("footer");

            if (_shell != null)
            {
                _shell.CloseClicked += HandleCloseRequested;
                _shell.UnpoweredText = "No power";
                if (_connectionRow != null)
                {
                    _shell.AddToHeader(_connectionRow);
                }
            }

            if (_valveToggle != null)
            {
                _valveToggle.ValueChanged += HandleValveChanged;
            }

            if (_releaseStepper != null)
            {
                _releaseStepper.DeltaRequested += HandleReleaseDeltaRequested;
            }
        }

        public void Bind(IMachineInterfaceViewModel viewModel)
        {
            if (viewModel is not CanisterInterfaceViewModel model)
            {
                return;
            }

            if (_shell != null)
            {
                _shell.ModelLabel = model.ModelLabel;
                // A canister draws no power; a burst one says so in its status, not as NO PWR.
                _shell.PowerOk = true;
            }

            if (_connectionRow != null)
            {
                _connectionRow.StatusText = model.ConnectionStatus;
                _connectionRow.ReadoutText = string.Empty;
                _connectionRow.DotTone = model.StatusTone;
            }

            if (_identity != null)
            {
                _identity.Title = model.DeviceTitle;
                _identity.Subtitle = model.Subtitle;
            }

            _statusChip?.SetContent(model.StatusHeadline, model.StatusBadgeText, model.StatusTone, model.StatusSubline);

            if (_pressureReadout != null)
            {
                _pressureReadout.ExternalLabel = model.TankLabel;
                _pressureReadout.InternalLabel = "Room";
                _pressureReadout.ExternalValue = model.TankPressureText;
                _pressureReadout.InternalValue = model.RoomPressureText;
                _pressureReadout.FlowGlyph = model.FlowGlyph;
                _pressureReadout.ExternalTone = model.TankTone;
                _pressureReadout.InternalTone = StatusTone.Neutral;
                _pressureReadout.FlowTone = model.FlowTone;
            }

            if (_flowStatusValue != null)
            {
                _flowStatusValue.text = model.FlowStatusText;
                StatusToneUtility.ApplyTone(_flowStatusValue, model.FlowStatusTone);
            }

            if (_contentsValue != null)
            {
                _contentsValue.text = model.ContentsText;
            }

            if (_valveToggle != null)
            {
                _valveToggle.IsOn = model.ValveOpen;
                _valveToggle.Locked = model.ControlsLocked;
            }

            if (_lockedHint != null)
            {
                _lockedHint.text = model.ControlsLocked ? "Valve torn away" : string.Empty;
            }

            if (_releaseStepper != null)
            {
                _releaseStepper.ValueText = model.ReleaseValueText;
                _releaseStepper.HintText = string.Empty;
                _releaseStepper.Locked = model.ControlsLocked;
            }

            if (_footer != null)
            {
                _footer.Text = model.FooterText;
            }
        }

        public void Disconnect()
        {
            if (_shell != null)
            {
                _shell.CloseClicked -= HandleCloseRequested;
            }

            if (_valveToggle != null)
            {
                _valveToggle.ValueChanged -= HandleValveChanged;
            }

            if (_releaseStepper != null)
            {
                _releaseStepper.DeltaRequested -= HandleReleaseDeltaRequested;
            }
        }

        private void HandleCloseRequested() => CloseRequested?.Invoke();

        private void HandleValveChanged(bool value) =>
            BoolControlChanged?.Invoke(MachineInterfaceControlIds.Atmos.Power, value);

        private void HandleReleaseDeltaRequested(float delta) =>
            NumericControlChanged?.Invoke(MachineInterfaceControlIds.Atmos.TargetPressure, delta);
    }
}
