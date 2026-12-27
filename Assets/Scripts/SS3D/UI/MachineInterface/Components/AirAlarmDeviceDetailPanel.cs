using SS3D.Systems.Atmospherics.Pipes;
using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Components
{
    [UxmlElement]
    public partial class AirAlarmDeviceDetailPanel : VisualElement
    {
        public event Action CloseRequested;

        /// <summary>A switch of the device, by its <see cref="MachineInterfaceControlIds.Atmos"/> id.</summary>
        public event Action<byte, bool> SettingSwitched;

        /// <summary>Steps taken on one of the device's numbers.</summary>
        public event Action<byte, float> SettingStepped;

        /// <summary>A number typed into one of the device's numbers.</summary>
        public event Action<byte, int> SettingEntered;

        public event Action<string, bool> FilterChanged;

        private readonly Label _deviceName;
        private readonly Label _deviceType;
        private readonly Button _closeButton;
        private readonly Label _roomPressure;
        private readonly Label _linePressure;
        private readonly ToggleSwitch _powerToggle;
        private readonly VisualElement _ventControls;
        private readonly NumericStepper _targetStepper;
        private readonly NumericStepper _lineStepper;
        private readonly CompactFilterToggle _roomCheck;
        private readonly CompactFilterToggle _lineCheck;
        private readonly CompactFilterToggle _overclock;
        private readonly Label _fan;
        private readonly VisualElement _scrubberControls;
        private readonly NumericStepper _flowStepper;
        private readonly CompactFilterToggle _siphonMode;
        private readonly CompactFilterToggle _wideMode;
        private readonly CompactFilterToggle _o2Filter;
        private readonly CompactFilterToggle _n2Filter;
        private readonly CompactFilterToggle _co2Filter;
        private readonly CompactFilterToggle _toxinsFilter;
        private bool _controlsLocked;

        public AirAlarmDeviceDetailPanel()
        {
            AddToClassList("air-alarm-device-detail");

            VisualElement header = new();
            header.AddToClassList("air-alarm-device-detail__header");

            VisualElement titles = new();
            titles.AddToClassList("air-alarm-device-detail__titles");

            _deviceName = new Label("Device");
            _deviceName.AddToClassList("air-alarm-device-detail__name");
            _deviceName.AddToClassList("font-titling");

            _deviceType = new Label("Vent unit");
            _deviceType.AddToClassList("air-alarm-device-detail__type");
            _deviceType.AddToClassList("font-terminal");

            titles.Add(_deviceName);
            titles.Add(_deviceType);

            _closeButton = new Button(() => CloseRequested?.Invoke()) { text = "✕" };
            _closeButton.AddToClassList("air-alarm-device-detail__close");
            _closeButton.AddToClassList("font-terminal");

            header.Add(titles);
            header.Add(_closeButton);

            // /tg/'s air alarm names both sides of a vent or scrubber: the room it works on and the line behind it.
            VisualElement pressures = new();
            pressures.AddToClassList("air-alarm-device-detail__pressures");
            _roomPressure = new Label("Room (external) — kPa");
            _linePressure = new Label("Line (internal) — kPa");
            foreach (Label pressure in new[] { _roomPressure, _linePressure })
            {
                pressure.AddToClassList("air-alarm-device-detail__pressure");
                pressure.AddToClassList("font-terminal");
                pressures.Add(pressure);
            }

            VisualElement body = new();
            body.AddToClassList("air-alarm-device-detail__body");

            VisualElement powerColumn = new();
            powerColumn.AddToClassList("air-alarm-device-detail__power-column");

            _powerToggle = new ToggleSwitch { OnLabel = "ON", OffLabel = "OFF" };
            _powerToggle.ValueChanged += value => SettingSwitched?.Invoke(MachineInterfaceControlIds.Atmos.Power, value);

            Label powerCaption = new Label("Pwr");
            powerCaption.AddToClassList("air-alarm-device-detail__power-caption");
            powerCaption.AddToClassList("font-arcade");

            powerColumn.Add(_powerToggle);
            powerColumn.Add(powerCaption);

            _roomCheck = CreateSwitch("Room", MachineInterfaceControlIds.Atmos.ChecksRoom);
            _lineCheck = CreateSwitch("Pipe", MachineInterfaceControlIds.Atmos.ChecksLine);
            _overclock = CreateSwitch("Overclock", MachineInterfaceControlIds.Atmos.Overclock);
            _siphonMode = CreateSwitch("Siphon", MachineInterfaceControlIds.Atmos.Siphon);
            _wideMode = CreateSwitch("Wide 3x3", MachineInterfaceControlIds.Atmos.Wide);

            _ventControls = new VisualElement();
            _ventControls.AddToClassList("air-alarm-device-detail__vent-controls");

            _targetStepper = CreateStepper(MachineInterfaceControlIds.Atmos.TargetPressure, typed: true);
            _targetStepper.HintText = "Room target";
            _lineStepper = CreateStepper(MachineInterfaceControlIds.Atmos.LineMinimum, typed: true);
            _lineStepper.HintText = "Pipe minimum";

            _ventControls.Add(_targetStepper);
            _ventControls.Add(_lineStepper);
            _ventControls.Add(CreateRow("Checks pressure of", _roomCheck, _lineCheck));
            VisualElement fanRow = CreateRow("Fan", _overclock);
            _fan = fanRow.Q<Label>(className: "air-alarm-device-detail__row-title");
            _ventControls.Add(fanRow);

            _scrubberControls = new VisualElement();
            _scrubberControls.AddToClassList("air-alarm-device-detail__scrubber-controls");

            _o2Filter = CreateFilter("O2");
            _n2Filter = CreateFilter("N2");
            _co2Filter = CreateFilter("CO2");
            _toxinsFilter = CreateFilter("Toxins");

            WireFilter(_o2Filter, "O2");
            WireFilter(_n2Filter, "N2");
            WireFilter(_co2Filter, "CO2");
            WireFilter(_toxinsFilter, "Toxins");

            _flowStepper = CreateStepper(MachineInterfaceControlIds.Atmos.FlowRate, typed: false);

            _scrubberControls.Add(_flowStepper);
            _scrubberControls.Add(CreateRow("Filters", _o2Filter, _n2Filter, _co2Filter, _toxinsFilter));
            _scrubberControls.Add(CreateRow("Mode", _siphonMode, _wideMode));

            body.Add(powerColumn);
            body.Add(_ventControls);
            body.Add(_scrubberControls);

            Add(header);
            Add(pressures);
            Add(body);

            SetDeviceKind(AirAlarmDeviceKind.Vent);
        }

        /// <summary>The room's pressure at the device, and the line's; NaN for a device with no line behind it.</summary>
        public void SetPressures(float roomKpa, float lineKpa)
        {
            _roomPressure.text = $"Room (external) {roomKpa:0} kPa";
            _linePressure.text = float.IsNaN(lineKpa) ? "Line (internal) no line" : $"Line (internal) {lineKpa:0} kPa";
        }

        [UxmlAttribute]
        public string DeviceName
        {
            get => _deviceName.text;
            set => _deviceName.text = value;
        }

        [UxmlAttribute]
        public string DeviceTypeLabel
        {
            get => _deviceType.text;
            set => _deviceType.text = value;
        }

        [UxmlAttribute]
        public AirAlarmDeviceKind DeviceKind
        {
            get => AirAlarmDeviceKind.Vent;
            set => SetDeviceKind(value);
        }

        [UxmlAttribute]
        public bool Powered
        {
            get => _powerToggle.IsOn;
            set => _powerToggle.IsOn = value;
        }

        /// <summary>A vent's two pressures; the one it doesn't check can't be set.</summary>
        public void SetVent(int targetKpa, int lineMinimumKpa, bool checksRoom, bool checksLine)
        {
            _targetStepper.ValueText = $"{targetKpa} kPa";
            _targetStepper.Locked = _controlsLocked || !checksRoom;
            _lineStepper.ValueText = $"{lineMinimumKpa} kPa";
            _lineStepper.Locked = _controlsLocked || !checksLine;
            _roomCheck.IsOn = checksRoom;
            _lineCheck.IsOn = checksLine;
        }

        /// <summary>A vent's fan; a broken one can't be overclocked.</summary>
        public void SetFan(int wearPercent, bool broken, bool overclocked)
        {
            _fan.text = broken ? "Fan broken" : wearPercent > 0 ? $"Fan {wearPercent}% worn" : "Fan";
            _overclock.IsOn = overclocked;
            _overclock.Locked = _controlsLocked || broken;
        }

        /// <summary>A scrubber's filters, speed and modes. A siphon takes every gas, so the filters have no say while it runs.</summary>
        public void SetScrubber(IReadOnlyDictionary<string, bool> filters, int flowRate, bool siphons, bool wide)
        {
            _flowStepper.ValueText = $"{ScrubberController.GetRatedFlowMolesPerSecond(flowRate):0} mol/s";
            _flowStepper.HintText = $"Flow rate {flowRate}/{AtmosPortConstants.ScrubberMaxFlowRate}";
            _siphonMode.IsOn = siphons;
            _wideMode.IsOn = wide;
            SetFilter(_o2Filter, "O2");
            SetFilter(_n2Filter, "N2");
            SetFilter(_co2Filter, "CO2");
            SetFilter(_toxinsFilter, "Toxins");

            void SetFilter(CompactFilterToggle toggle, string key)
            {
                toggle.IsOn = filters != null && filters.TryGetValue(key, out bool on) && on;
                toggle.Locked = _controlsLocked || siphons;
            }
        }

        [UxmlAttribute]
        public bool ControlsLocked
        {
            get => _controlsLocked;
            set
            {
                _controlsLocked = value;
                EnableInClassList("air-alarm-device-detail--locked", value);
                _powerToggle.Locked = value;
                _flowStepper.Locked = value;
                foreach (CompactFilterToggle toggle in new[] { _roomCheck, _lineCheck, _overclock, _siphonMode, _wideMode })
                {
                    toggle.Locked = value;
                }
            }
        }

        private void SetDeviceKind(AirAlarmDeviceKind kind)
        {
            _ventControls.style.display = kind == AirAlarmDeviceKind.Vent ? DisplayStyle.Flex : DisplayStyle.None;
            _scrubberControls.style.display = kind == AirAlarmDeviceKind.Scrubber ? DisplayStyle.Flex : DisplayStyle.None;
            DeviceTypeLabel = kind == AirAlarmDeviceKind.Vent ? "Vent unit" : "Scrubber unit";
        }

        private static VisualElement CreateRow(string title, params VisualElement[] controls)
        {
            VisualElement row = new();
            row.AddToClassList("air-alarm-device-detail__row");
            Label label = new(title);
            label.AddToClassList("air-alarm-device-detail__row-title");
            label.AddToClassList("font-body");
            row.Add(label);
            foreach (VisualElement control in controls)
            {
                row.Add(control);
            }

            return row;
        }

        private static CompactFilterToggle CreateFilter(string label) => new() { FilterLabel = label };

        private CompactFilterToggle CreateSwitch(string label, byte controlId)
        {
            CompactFilterToggle toggle = CreateFilter(label);
            toggle.ValueChanged += value => SettingSwitched?.Invoke(controlId, value);
            return toggle;
        }

        private NumericStepper CreateStepper(byte controlId, bool typed)
        {
            NumericStepper stepper = new() { Typed = typed };
            stepper.DeltaRequested += delta => SettingStepped?.Invoke(controlId, delta);
            stepper.ValueEntered += value => SettingEntered?.Invoke(controlId, value);
            return stepper;
        }

        private void WireFilter(CompactFilterToggle toggle, string key)
        {
            toggle.ValueChanged += value => FilterChanged?.Invoke(key, value);
        }
    }

    public enum AirAlarmDeviceKind
    {
        Vent = 0,
        Scrubber = 1,
    }
}
