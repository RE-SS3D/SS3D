using SS3D.Systems.Atmospherics.Pipes;
using SS3D.UI.MachineInterface.Components;
using System;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Bindings
{
    public sealed class PumpInterfaceBinder : IMachineInterfaceBinder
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
        private readonly AtmosIdReaderRow _idReader;
        private readonly ToggleSwitch _powerToggle;
        private readonly Label _targetGatedHint;
        private readonly NumericStepper _targetStepper;
        private readonly VisualElement _targetColumn;
        private readonly Label _targetTitle;
        private readonly DeviceFooter _footer;

        public PumpInterfaceBinder(VisualElement root)
        {
            _shell = root.Q<DiegeticDeviceShell>("device-shell") ?? root.Q<DiegeticDeviceShell>();
            VisualElement queryRoot = _shell?.ScreenContent ?? root;

            _connectionRow = queryRoot.Q<ConnectionStatusRow>("connection-row");
            _identity = queryRoot.Q<DeviceIdentityBlock>("identity");
            _statusChip = queryRoot.Q<GlanceableStatusChip>("status-chip");
            _pressureReadout = queryRoot.Q<PressureFlowReadout>("pressure-readout");
            _flowStatusValue = queryRoot.Q<Label>("flow-status-value");
            _idReader = queryRoot.Q<AtmosIdReaderRow>("id-reader");
            _powerToggle = queryRoot.Q<ToggleSwitch>("power-toggle");
            _targetGatedHint = queryRoot.Q<Label>("target-gated-hint");
            _targetStepper = queryRoot.Q<NumericStepper>("target-stepper");
            _targetColumn = queryRoot.Q<VisualElement>("target-column");
            _targetTitle = queryRoot.Q<Label>("target-title");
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

            if (_idReader != null)
            {
                _idReader.ReadRequested += HandleReadRequested;
            }

            if (_powerToggle != null)
            {
                _powerToggle.ValueChanged += HandlePowerChanged;
            }

            if (_targetStepper != null)
            {
                _targetStepper.DeltaRequested += HandleTargetDeltaRequested;
            }
        }

        public void Bind(IMachineInterfaceViewModel viewModel)
        {
            if (viewModel is not PumpInterfaceViewModel model)
            {
                return;
            }

            if (_shell != null)
            {
                _shell.ModelLabel = model.ModelLabel;
                _shell.PowerOk = model.ChassisPowerOk;
            }

            if (_connectionRow != null)
            {
                _connectionRow.StatusText = model.ConnectionStatus;
                _connectionRow.ReadoutText = string.Empty;
                _connectionRow.DotTone = GetConnectionTone(model.Scenario);
            }

            if (_identity != null)
            {
                _identity.Title = model.DeviceTitle;
                _identity.Subtitle = model.Subtitle;
            }

            StatusTone statusTone = GetScenarioTone(model.Scenario);
            _statusChip?.SetContent(model.StatusHeadline, model.StatusBadgeText, statusTone, model.StatusSubline);

            if (_pressureReadout != null)
            {
                bool thermal = model.Regulation == PumpRegulation.Temperature;
                _pressureReadout.ExternalLabel = thermal ? "Line" : "Inlet";
                _pressureReadout.InternalLabel = thermal ? "Target" : "Outlet";
                _pressureReadout.ExternalValue = model.InletPressureText;
                _pressureReadout.InternalValue = model.OutletPressureText;
                _pressureReadout.FlowGlyph = model.FlowGlyph;
                _pressureReadout.ExternalTone = model.InletTone;
                _pressureReadout.InternalTone = model.OutletTone;
                _pressureReadout.FlowTone = model.FlowTone;
            }

            if (_flowStatusValue != null)
            {
                _flowStatusValue.text = model.FlowStatusText;
                StatusToneUtility.ApplyTone(_flowStatusValue, model.FlowStatusTone);
            }

            BindAccess(model);

            bool locked = !model.AccessGranted;
            string gatedHint = locked ? "Locked — read ID" : string.Empty;

            if (_powerToggle != null)
            {
                _powerToggle.IsOn = model.Powered;
                _powerToggle.Locked = locked;
            }

            if (_targetGatedHint != null)
            {
                _targetGatedHint.text = gatedHint;
            }

            if (_targetStepper != null)
            {
                _targetStepper.ValueText = model.TargetValueText;
                _targetStepper.HintText = string.Empty;
                _targetStepper.Locked = locked;
            }

            if (_targetColumn != null)
            {
                _targetColumn.style.display = model.Regulation == PumpRegulation.None ? DisplayStyle.None : DisplayStyle.Flex;
            }

            if (_targetTitle != null)
            {
                _targetTitle.text = model.TargetTitle;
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

            if (_idReader != null)
            {
                _idReader.ReadRequested -= HandleReadRequested;
            }

            if (_powerToggle != null)
            {
                _powerToggle.ValueChanged -= HandlePowerChanged;
            }

            if (_targetStepper != null)
            {
                _targetStepper.DeltaRequested -= HandleTargetDeltaRequested;
            }
        }

        private void HandleCloseRequested() => CloseRequested?.Invoke();

        private void HandleReadRequested() =>
            ActionControlChanged?.Invoke(MachineInterfaceControlIds.Atmos.ReadId, 0);

        private void HandlePowerChanged(bool value) =>
            BoolControlChanged?.Invoke(MachineInterfaceControlIds.Atmos.Power, value);

        private void HandleTargetDeltaRequested(float delta) =>
            NumericControlChanged?.Invoke(MachineInterfaceControlIds.Atmos.TargetPressure, delta);

        private void BindAccess(PumpInterfaceViewModel model)
        {
            if (_idReader == null)
            {
                return;
            }

            // A thermomachine has no ID gate (/tg/ thermomachine.dm has no req_access): no reader to show.
            _idReader.style.display = model.Regulation == PumpRegulation.Temperature ? DisplayStyle.None : DisplayStyle.Flex;
            _idReader.SetIdleSubline(model.IdReaderSubline);
            _idReader.SetGrantedSubline("Power and target pressure unlocked for this session");
            _idReader.SetAccessState(model.AccessScanning, model.AccessGranted, model.AccessDenied);
        }

        private static StatusTone GetScenarioTone(PumpScenario scenario)
        {
            return scenario switch
            {
                PumpScenario.Pumping => StatusTone.Success,
                PumpScenario.Starved => StatusTone.Warning,
                PumpScenario.Fault => StatusTone.Danger,
                _ => StatusTone.Neutral,
            };
        }

        private static StatusTone GetConnectionTone(PumpScenario scenario)
        {
            return scenario switch
            {
                PumpScenario.Pumping => StatusTone.Success,
                PumpScenario.Starved => StatusTone.Warning,
                PumpScenario.Fault => StatusTone.Danger,
                _ => StatusTone.Info,
            };
        }
    }
}
