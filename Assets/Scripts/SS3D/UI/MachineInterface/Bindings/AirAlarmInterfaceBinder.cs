using SS3D.Systems.Atmospherics.Pipes;
using SS3D.UI.MachineInterface.Components;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Bindings
{
    public class AirAlarmInterfaceBinder : IMachineInterfaceBinder
    {
        private static readonly string[] FilterKeys = { "O2", "N2", "CO2", "Toxins" };

        private const int ModesPerRow = 2;

        /// <summary>/tg/'s modes and what each does, its dangerous ones in red.</summary>
        private static readonly (AirAlarmPresetMode Mode, string Title, string Description, PresetModeAccent Accent)[] Modes =
        {
            (AirAlarmPresetMode.Filtering, "Filtering", "Scrubs out CO2", PresetModeAccent.Rust),
            (AirAlarmPresetMode.Contaminated, "Contaminated", "Scrubs all contaminants, fast", PresetModeAccent.Info),
            (AirAlarmPresetMode.Draught, "Draught", "Siphons air while replacing it", PresetModeAccent.Info),
            (AirAlarmPresetMode.Refill, "Refill", "Triples vent pressure", PresetModeAccent.Danger),
            (AirAlarmPresetMode.Cycle, "Cycle", "Empties the room, then refills it", PresetModeAccent.Danger),
            (AirAlarmPresetMode.Siphon, "Siphon", "Siphons air out of the room", PresetModeAccent.Danger),
            (AirAlarmPresetMode.Panic, "Panic Siphon", "Siphons the room empty, fast", PresetModeAccent.Danger),
            (AirAlarmPresetMode.Off, "Off", "Shuts off vents and scrubbers", PresetModeAccent.Steel),
        };

        public event Action CloseRequested;

        public event Action<byte, bool> BoolControlChanged;

        public event Action<byte, float> NumericControlChanged;

        public event Action<byte, int> ActionControlChanged;

        private readonly DiegeticDeviceShell _shell;
        private readonly ConnectionStatusRow _connectionRow;
        private readonly DeviceIdentityBlock _identity;
        private readonly GlanceableStatusChip _statusChip;
        private readonly ReadoutMetricTile _pressureTile;
        private readonly ReadoutMetricTile _temperatureTile;
        private readonly VisualElement _gasList;
        private readonly AtmosIdReaderRow _idReader;
        private readonly Label _modeLockedHint;
        private readonly Dictionary<AirAlarmPresetMode, PresetModeButton> _modeButtons = new();
        private readonly Label _readingSource;
        private readonly CompactFilterToggle _warnings;
        private readonly VisualElement _deviceList;
        private readonly List<ConnectedDeviceRow> _deviceRows = new();
        private readonly AirAlarmDeviceDetailPanel _deviceDetail;
        private readonly DeviceFooter _footer;

        public AirAlarmInterfaceBinder(VisualElement root)
        {
            _shell = root.Q<DiegeticDeviceShell>("device-shell") ?? root.Q<DiegeticDeviceShell>();
            VisualElement queryRoot = _shell?.ScreenContent ?? root;

            _connectionRow = queryRoot.Q<ConnectionStatusRow>("connection-row");
            _identity = queryRoot.Q<DeviceIdentityBlock>("identity");
            _statusChip = queryRoot.Q<GlanceableStatusChip>("status-chip");
            _pressureTile = queryRoot.Q<ReadoutMetricTile>("pressure-tile");
            _temperatureTile = queryRoot.Q<ReadoutMetricTile>("temperature-tile");
            _gasList = queryRoot.Q<VisualElement>("gas-list");
            _idReader = queryRoot.Q<AtmosIdReaderRow>("id-reader");
            _modeLockedHint = queryRoot.Q<Label>("mode-locked-hint");
            BuildModeButtons(queryRoot.Q<VisualElement>("mode-grid"));
            _readingSource = queryRoot.Q<Label>("reading-source");
            _warnings = queryRoot.Q<CompactFilterToggle>("warnings");
            _deviceList = queryRoot.Q<VisualElement>("device-list");
            _deviceDetail = queryRoot.Q<AirAlarmDeviceDetailPanel>("device-detail");
            _footer = queryRoot.Q<DeviceFooter>("footer");

            if (_shell != null)
            {
                _shell.CloseClicked += HandleCloseRequested;
                if (_connectionRow != null)
                {
                    _shell.AddToHeader(_connectionRow);
                }
            }

            if (_idReader != null)
            {
                _idReader.ReadRequested += HandleReadRequested;
            }

            if (_warnings != null)
            {
                _warnings.ValueChanged += HandleWarningsChanged;
            }

            if (_deviceDetail != null)
            {
                _deviceDetail.CloseRequested += HandleDeviceDetailCloseRequested;
                _deviceDetail.SettingSwitched += HandleSettingSwitched;
                _deviceDetail.SettingStepped += HandleSettingStepped;
                _deviceDetail.SettingEntered += HandleSettingEntered;
                _deviceDetail.FilterChanged += HandleDeviceFilterChanged;
            }
        }

        public void Bind(IMachineInterfaceViewModel viewModel)
        {
            if (viewModel is not AirAlarmInterfaceViewModel model)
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
                _connectionRow.ReadoutText = model.DeviceCountText;
                _connectionRow.DotTone = GetConnectionTone(model.Scenario);
            }

            if (_identity != null)
            {
                _identity.Title = model.DeviceTitle;
                _identity.Subtitle = model.Subtitle;
            }

            StatusTone statusTone = GetScenarioTone(model.Scenario);
            _statusChip?.SetContent(model.StatusHeadline, model.StatusBadgeText, statusTone, model.AlarmSubline);

            if (_pressureTile != null)
            {
                _pressureTile.Label = "Pressure";
                _pressureTile.Value = model.PressureText;
                _pressureTile.Tone = model.PressureTone;
            }

            if (_temperatureTile != null)
            {
                _temperatureTile.Label = "Temperature";
                _temperatureTile.Value = model.TemperatureText;
                _temperatureTile.Tone = model.TemperatureTone;
            }

            if (_readingSource != null)
            {
                _readingSource.text = model.ReadsSensor ? "From the room's gas sensor" : string.Empty;
            }

            if (_warnings != null)
            {
                _warnings.IsOn = model.WarnsOnUnsafeAir;
                _warnings.Locked = !model.AccessGranted;
            }

            BindGasRows(model.GasReadouts);
            BindAccess(model);
            BindModes(model);
            BindDevices(model);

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

            if (_warnings != null)
            {
                _warnings.ValueChanged -= HandleWarningsChanged;
            }

            if (_deviceDetail != null)
            {
                _deviceDetail.CloseRequested -= HandleDeviceDetailCloseRequested;
                _deviceDetail.SettingSwitched -= HandleSettingSwitched;
                _deviceDetail.SettingStepped -= HandleSettingStepped;
                _deviceDetail.SettingEntered -= HandleSettingEntered;
                _deviceDetail.FilterChanged -= HandleDeviceFilterChanged;
            }
        }

        private void HandleCloseRequested() => CloseRequested?.Invoke();

        private void HandleReadRequested() =>
            ActionControlChanged?.Invoke(MachineInterfaceControlIds.Atmos.ReadId, 0);

        private void HandlePresetModeSelected(AirAlarmPresetMode mode) =>
            ActionControlChanged?.Invoke(MachineInterfaceControlIds.Atmos.PresetMode, (int)mode);

        private void HandleDeviceDetailCloseRequested() =>
            ActionControlChanged?.Invoke(MachineInterfaceControlIds.Atmos.CloseDevice, 0);

        private void HandleWarningsChanged(bool value) =>
            BoolControlChanged?.Invoke(MachineInterfaceControlIds.Atmos.Warnings, value);

        private void HandleSettingSwitched(byte controlId, bool value) => BoolControlChanged?.Invoke(controlId, value);

        private void HandleSettingStepped(byte controlId, float delta) => NumericControlChanged?.Invoke(controlId, delta);

        private void HandleSettingEntered(byte controlId, int value) => ActionControlChanged?.Invoke(controlId, value);

        private void HandleDeviceRowClicked(int deviceIndex) =>
            ActionControlChanged?.Invoke(MachineInterfaceControlIds.Atmos.SelectDevice, deviceIndex);

        private void HandleDeviceFilterChanged(string key, bool _)
        {
            int filterIndex = Array.IndexOf(FilterKeys, key);
            if (filterIndex >= 0)
            {
                ActionControlChanged?.Invoke(MachineInterfaceControlIds.Atmos.DeviceFilter, filterIndex);
            }
        }

        private void BindGasRows(IReadOnlyList<AirAlarmGasReadout> rows)
        {
            if (_gasList == null)
            {
                return;
            }

            _gasList.Clear();
            foreach (AirAlarmGasReadout row in rows)
            {
                GasBarRow barRow = new()
                {
                    GasLabel = row.Label,
                    ValueText = $"{row.Percent:0.0}%",
                    ValueTone = row.ValueTone,
                    BarTone = row.BarTone,
                };
                _gasList.Add(barRow);
                barRow.FillPct = row.Percent;
            }
        }

        private void BindAccess(AirAlarmInterfaceViewModel model)
        {
            if (_idReader == null)
            {
                return;
            }

            _idReader.SetIdleSubline(model.IdReaderSubline);
            _idReader.SetGrantedSubline("Preset modes and device control unlocked for this session");
            _idReader.SetAccessState(model.AccessScanning, model.AccessGranted, model.AccessDenied);
        }

        private void BindModes(AirAlarmInterfaceViewModel model)
        {
            bool locked = !model.AccessGranted;

            if (_modeLockedHint != null)
            {
                _modeLockedHint.text = locked ? "Locked — read ID to change" : string.Empty;
            }

            foreach (KeyValuePair<AirAlarmPresetMode, PresetModeButton> mode in _modeButtons)
            {
                mode.Value.Active = model.ActiveMode == mode.Key;
                mode.Value.Disabled = locked;
            }
        }

        private void BuildModeButtons(VisualElement grid)
        {
            if (grid == null)
            {
                return;
            }

            grid.Clear();
            VisualElement row = null;
            foreach ((AirAlarmPresetMode mode, string title, string description, PresetModeAccent accent) in Modes)
            {
                if (row == null || row.childCount == ModesPerRow)
                {
                    row = new VisualElement();
                    row.AddToClassList("air-alarm-mode-row");
                    grid.Add(row);
                }

                PresetModeButton button = new() { name = $"mode-{mode}", Title = title, Description = description, Accent = accent };
                button.Clicked += () => HandlePresetModeSelected(mode);
                button.EnableInClassList("air-alarm-mode--left", row.childCount == 0);
                row.Add(button);
                _modeButtons[mode] = button;
            }
        }

        private void BindDevices(AirAlarmInterfaceViewModel model)
        {
            if (_deviceList == null)
            {
                return;
            }

            // The rows are kept and updated in place. Rebuilt on every refresh, the row under the pointer was a new one by
            // the time the button came up, and about half the clicks were lost.
            if (_deviceRows.Count == 0)
            {
                _deviceList.Clear();
            }

            while (_deviceRows.Count > model.ConnectedDevices.Count)
            {
                _deviceRows[^1].RemoveFromHierarchy();
                _deviceRows.RemoveAt(_deviceRows.Count - 1);
            }

            AirAlarmConnectedDevice selected = null;
            for (int index = 0; index < model.ConnectedDevices.Count; index++)
            {
                AirAlarmConnectedDevice device = model.ConnectedDevices[index];
                if (device.Id == model.SelectedDeviceId)
                {
                    selected = device;
                }

                if (index == _deviceRows.Count)
                {
                    ConnectedDeviceRow added = new();
                    int deviceIndex = index;
                    added.Clicked += () => HandleDeviceRowClicked(deviceIndex);
                    _deviceRows.Add(added);
                    _deviceList.Add(added);
                }

                ConnectedDeviceRow row = _deviceRows[index];
                row.TypeLabel = device.Kind == AirAlarmConnectedDeviceKind.Vent ? "VENT" : "SCRUBBER";
                row.DeviceName = device.Name;
                row.StateText = DeviceState(device);
                row.Powered = device.Powered && !device.FanBroken;
                row.Selected = device.Id == model.SelectedDeviceId;
            }

            if (_deviceDetail == null)
            {
                return;
            }

            if (selected == null)
            {
                _deviceDetail.style.display = DisplayStyle.None;
                return;
            }

            _deviceDetail.style.display = DisplayStyle.Flex;
            _deviceDetail.DeviceName = selected.Name;
            _deviceDetail.DeviceKind = selected.Kind == AirAlarmConnectedDeviceKind.Vent
                ? AirAlarmDeviceKind.Vent
                : AirAlarmDeviceKind.Scrubber;
            _deviceDetail.Powered = selected.Powered;
            _deviceDetail.SetPressures(selected.RoomKpa, selected.LineKpa);
            _deviceDetail.ControlsLocked = !model.AccessGranted;
            _deviceDetail.SetVent(Mathf.RoundToInt(selected.TargetKpa), selected.LineMinimumKpa, selected.ChecksRoom, selected.ChecksLine);
            _deviceDetail.SetFan(selected.FanWearPercent, selected.FanBroken, selected.Overclocked);
            _deviceDetail.SetScrubber(selected.Filters, selected.FlowRate, selected.Siphons, selected.Wide);
        }

        /// <summary>
        /// On, off or broken, then the room's pressure and the line's, as /tg/'s air alarm lists each vent's and scrubber's
        /// external and internal pressure: "On · 101 / 340 kPa", "Off · 98 kPa / no line".
        /// </summary>
        public static string DeviceState(AirAlarmConnectedDevice device)
        {
            string line = float.IsNaN(device.LineKpa) ? " kPa / no line" : $" / {device.LineKpa:0} kPa";
            string state = device.FanBroken ? "Broken" : device.Powered ? "On" : "Off";
            return $"{state} · {device.RoomKpa:0}{line}";
        }

        private static StatusTone GetScenarioTone(AirAlarmScenario scenario)
        {
            return scenario switch
            {
                AirAlarmScenario.Warning => StatusTone.Warning,
                AirAlarmScenario.Danger => StatusTone.Danger,
                _ => StatusTone.Success,
            };
        }

        private static StatusTone GetConnectionTone(AirAlarmScenario scenario)
        {
            return scenario switch
            {
                AirAlarmScenario.Warning => StatusTone.Warning,
                AirAlarmScenario.Danger => StatusTone.Danger,
                _ => StatusTone.Success,
            };
        }
    }
}
