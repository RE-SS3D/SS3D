using System;
using SS3D.UI.MachineInterface.Components;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Bindings
{
    /// <summary>
    /// A fuel generator's panel (/tg/ <c>PortableGenerator.jsx</c>), in the gravity generator's look: the chip, the fuel with
    /// its time and eject button, the switch with the power levels, and the heat. Tones are classes from
    /// <c>GravityGeneratorInterface.uss</c>; the levels and the button are in <c>GeneratorInterface.uss</c>.
    /// </summary>
    public sealed class GeneratorBinder : IMachineInterfaceBinder
    {
        public event Action CloseRequested;

        public event Action<byte, bool> BoolControlChanged;

        public event Action<byte, float> NumericControlChanged;

        public event Action<byte, int> ActionControlChanged;

        private const int LevelButtons = 5;

        private static readonly (StatusTone Tone, string Suffix)[] Tones =
        {
            (StatusTone.Success, "ok"),
            (StatusTone.Warning, "warn"),
            (StatusTone.Danger, "danger"),
        };

        private readonly DiegeticDeviceShell _shell;
        private readonly DeviceIdentityBlock _identity;
        private readonly GlanceableStatusChip _statusChip;
        private readonly Label _sheets;
        private readonly VisualElement _timeTag;
        private readonly Label _timeText;
        private readonly VisualElement _fuelBar;
        private readonly VisualElement _fuelFill;
        private readonly Label _fuelHint;
        private readonly Button _eject;
        private readonly ToggleSwitch _power;
        private readonly Label _output;
        private readonly Button[] _levels = new Button[LevelButtons];
        private readonly VisualElement _heatTag;
        private readonly Label _heatText;
        private readonly VisualElement _heatBar;
        private readonly VisualElement _heatFill;
        private readonly Label _heatHint;

        public GeneratorBinder(VisualElement root)
        {
            _shell = root.Q<DiegeticDeviceShell>("device-shell") ?? root.Q<DiegeticDeviceShell>();
            VisualElement screen = _shell?.ScreenContent ?? root;

            _identity = screen.Q<DeviceIdentityBlock>("identity");
            _statusChip = screen.Q<GlanceableStatusChip>("status-chip");
            _sheets = screen.Q<Label>("fuel-value");
            _timeTag = screen.Q<VisualElement>("fuel-time");
            _timeText = screen.Q<Label>("fuel-time-text");
            _fuelBar = screen.Q<VisualElement>("fuel-bar");
            _fuelFill = screen.Q<VisualElement>("fuel-fill");
            _fuelHint = screen.Q<Label>("fuel-hint");
            _eject = screen.Q<Button>("eject");
            _power = screen.Q<ToggleSwitch>("power-toggle");
            _output = screen.Q<Label>("output");
            _heatTag = screen.Q<VisualElement>("heat-tag");
            _heatText = screen.Q<Label>("heat-text");
            _heatBar = screen.Q<VisualElement>("heat-bar");
            _heatFill = screen.Q<VisualElement>("heat-fill");
            _heatHint = screen.Q<Label>("heat-hint");

            for (int i = 0; i < LevelButtons; i++)
            {
                int level = i + 1;
                _levels[i] = screen.Q<Button>("level-" + level);
                if (_levels[i] != null)
                {
                    _levels[i].clicked += () => ActionControlChanged?.Invoke(MachineInterfaceControlIds.Generator.Level, level);
                }
            }

            if (_shell != null)
            {
                _shell.CloseClicked += HandleCloseRequested;
            }

            if (_power != null)
            {
                _power.ValueChanged += HandlePowerChanged;
            }

            if (_eject != null)
            {
                _eject.clicked += HandleEject;
            }
        }

        public void Bind(IMachineInterfaceViewModel viewModel)
        {
            if (viewModel is not GeneratorInterfaceViewModel model)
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
                _identity.Subtitle = model.Subtitle;
            }

            _statusChip?.SetContent(model.StatusHeadline, model.StatusBadgeText, model.StatusTone, model.StatusSubline);

            SetText(_sheets, model.Sheets.ToString());
            SetTone(_timeTag, "gravity-tag--", model.FuelTone);
            SetText(_timeText, model.TimeLeftText);
            ShowBar(_fuelBar, _fuelFill, model.FuelTone, model.FuelPercent);
            SetText(_fuelHint, model.FuelHint);
            _eject?.SetEnabled(model.CanEject);

            if (_power != null)
            {
                _power.IsOn = model.Running;
                _power.Locked = model.SwitchLocked;
            }

            SetText(_output, model.OutputText);
            for (int i = 0; i < LevelButtons; i++)
            {
                _levels[i]?.EnableInClassList("generator-level--on", i + 1 == model.Level);
            }

            _levels[LevelButtons - 1]?.EnableInClassList("gravity-hidden", !model.LimiterOff);

            SetTone(_heatTag, "gravity-tag--", model.HeatTone);
            SetText(_heatText, model.HeatText);
            ShowBar(_heatBar, _heatFill, model.HeatTone, model.HeatPercent);
            SetText(_heatHint, model.HeatHint);
            _heatHint?.EnableInClassList("gravity-hidden", string.IsNullOrEmpty(model.HeatHint));
        }

        public void Disconnect()
        {
            if (_shell != null)
            {
                _shell.CloseClicked -= HandleCloseRequested;
            }

            if (_power != null)
            {
                _power.ValueChanged -= HandlePowerChanged;
            }

            if (_eject != null)
            {
                _eject.clicked -= HandleEject;
            }
        }

        private static void ShowBar(VisualElement bar, VisualElement fill, StatusTone tone, int percent)
        {
            SetTone(bar, "gravity-bar--", tone);
            if (fill != null)
            {
                fill.style.width = Length.Percent(percent);
            }
        }

        private static void SetTone(VisualElement element, string prefix, StatusTone tone)
        {
            if (element == null)
            {
                return;
            }

            foreach ((StatusTone each, string suffix) in Tones)
            {
                element.EnableInClassList(prefix + suffix, each == tone);
            }
        }

        private static void SetText(Label label, string text)
        {
            if (label != null)
            {
                label.text = text;
            }
        }

        private void HandleCloseRequested() => CloseRequested?.Invoke();

        private void HandlePowerChanged(bool value) => BoolControlChanged?.Invoke(MachineInterfaceControlIds.Generator.Power, value);

        private void HandleEject() => ActionControlChanged?.Invoke(MachineInterfaceControlIds.Generator.Eject, 0);
    }
}
