using System;
using SS3D.UI.MachineInterface.Components;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Bindings
{
    /// <summary>
    /// The gravity generator's panel (the UI bible's "Gravity generator", after /tg/ <c>GravityGenerator.jsx</c>): the
    /// chip, the gravity charge with its Charge Mode tag, bar and time, and the breaker with the room's power. Tones are
    /// classes from <c>GravityGeneratorInterface.uss</c>.
    /// </summary>
    public sealed class GravityGeneratorBinder : IMachineInterfaceBinder
    {
        public event Action CloseRequested;

        public event Action<byte, bool> BoolControlChanged;

        public event Action<byte, float> NumericControlChanged;

        public event Action<byte, int> ActionControlChanged;

        private const string HiddenClass = "gravity-hidden";

        private static readonly (StatusTone Tone, string Suffix)[] Tones =
        {
            (StatusTone.Success, "ok"),
            (StatusTone.Warning, "warn"),
            (StatusTone.Danger, "danger"),
        };

        private static readonly (GravityChargeModeIcon Icon, string Suffix)[] ModeIcons =
        {
            (GravityChargeModeIcon.Full, "full"),
            (GravityChargeModeIcon.Up, "up"),
            (GravityChargeModeIcon.Down, "down"),
            (GravityChargeModeIcon.None, "none"),
        };

        private readonly DiegeticDeviceShell _shell;
        private readonly DeviceIdentityBlock _identity;
        private readonly GlanceableStatusChip _statusChip;
        private readonly VisualElement _readings;
        private readonly VisualElement _noData;
        private readonly Label _chargeValue;
        private readonly VisualElement _chargeMode;
        private readonly VisualElement _chargeModeIcon;
        private readonly Label _chargeModeText;
        private readonly VisualElement _chargeBar;
        private readonly VisualElement _chargeFill;
        private readonly Label _chargeHint;
        private readonly ToggleSwitch _power;
        private readonly Label _breakerHint;
        private readonly VisualElement _roomPower;
        private readonly Label _roomPowerText;

        public GravityGeneratorBinder(VisualElement root)
        {
            _shell = root.Q<DiegeticDeviceShell>("device-shell") ?? root.Q<DiegeticDeviceShell>();
            VisualElement queryRoot = _shell?.ScreenContent ?? root;

            _identity = queryRoot.Q<DeviceIdentityBlock>("identity");
            _statusChip = queryRoot.Q<GlanceableStatusChip>("status-chip");
            _readings = queryRoot.Q<VisualElement>("readings");
            _noData = queryRoot.Q<VisualElement>("no-data");
            _chargeValue = queryRoot.Q<Label>("charge-value");
            _chargeMode = queryRoot.Q<VisualElement>("charge-mode");
            _chargeModeIcon = queryRoot.Q<VisualElement>("charge-mode-icon");
            _chargeModeText = queryRoot.Q<Label>("charge-mode-text");
            _chargeBar = queryRoot.Q<VisualElement>("charge-bar");
            _chargeFill = queryRoot.Q<VisualElement>("charge-fill");
            _chargeHint = queryRoot.Q<Label>("charge-hint");
            _power = queryRoot.Q<ToggleSwitch>("power-toggle");
            _breakerHint = queryRoot.Q<Label>("breaker-hint");
            _roomPower = queryRoot.Q<VisualElement>("room-power");
            _roomPowerText = queryRoot.Q<Label>("room-power-text");

            if (_shell != null)
            {
                _shell.CloseClicked += HandleCloseRequested;
            }

            if (_power != null)
            {
                _power.ValueChanged += HandlePowerChanged;
            }
        }

        public void Bind(IMachineInterfaceViewModel viewModel)
        {
            if (viewModel is not GravityGeneratorInterfaceViewModel model)
            {
                return;
            }

            if (_shell != null)
            {
                _shell.ModelLabel = model.ModelLabel;
                _shell.PowerOk = model.RoomPowered;
            }

            if (_identity != null)
            {
                _identity.Title = model.Title;
                _identity.Subtitle = model.Subtitle;
            }

            _statusChip?.SetContent(model.StatusHeadline, model.StatusBadgeText, model.StatusTone, model.StatusSubline);
            _readings?.EnableInClassList(HiddenClass, !model.Operational);
            _noData?.EnableInClassList(HiddenClass, model.Operational);

            if (_chargeValue != null)
            {
                _chargeValue.text = model.ChargePercent.ToString();
            }

            SetTone(_chargeMode, "gravity-tag--", model.ChargeModeTone);
            if (_chargeModeIcon != null)
            {
                foreach ((GravityChargeModeIcon icon, string suffix) in ModeIcons)
                {
                    _chargeModeIcon.EnableInClassList("gravity-tag__icon--" + suffix, icon == model.ChargeModeIcon);
                }
            }

            if (_chargeModeText != null)
            {
                _chargeModeText.text = model.ChargeModeText;
            }

            SetTone(_chargeBar, "gravity-bar--", model.ChargeTone);
            if (_chargeFill != null)
            {
                _chargeFill.style.width = Length.Percent(model.ChargePercent);
            }

            SetText(_chargeHint, model.ChargeHint);

            if (_power != null)
            {
                _power.IsOn = model.PowerOn;
                _power.Locked = model.PowerLocked;
            }

            SetText(_breakerHint, model.BreakerHint);
            _roomPower?.EnableInClassList("gravity-room--off", !model.RoomPowered);
            if (_roomPowerText != null)
            {
                _roomPowerText.text = model.RoomPowerText;
            }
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
            if (label == null)
            {
                return;
            }

            label.text = text;
            label.EnableInClassList(HiddenClass, string.IsNullOrEmpty(text));
        }

        private void HandleCloseRequested() => CloseRequested?.Invoke();

        private void HandlePowerChanged(bool value) =>
            BoolControlChanged?.Invoke(MachineInterfaceControlIds.Gravity.Breaker, value);
    }
}
