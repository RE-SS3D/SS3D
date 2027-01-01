using System;
using SS3D.Systems.Electricity;
using SS3D.UI.MachineInterface.Components;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.WardTakahashi
{
    /// <summary>
    /// The APC's screen, in /tg/'s order: the lock, the breaker, cell and charge mode, then the three channels. Locked, every
    /// reading stays and only the switches go dead.
    /// </summary>
    [UxmlElement]
    public partial class WtApcScreen : WtTerminal
    {
        public event Action LockPressed;

        public event Action<bool> BreakerSwitched;

        public event Action<bool> ChargeModeSwitched;

        private readonly WtLock _lock = new();
        private readonly WtReading _supply = new("kW");
        private readonly WtLiveNumber _supplyWord = new("wt-row__word");
        private readonly WtSwitch _breaker;
        private readonly WtReading _charge = new("%");
        private readonly WtSegmentBar _chargeBar = new();
        private readonly WtLiveNumber _chargeWord = new("wt-row__word");
        private readonly WtSwitch _chargeMode;
        private readonly WtReading _load = new("kW");
        private (bool Granted, bool Scanning, bool Denied)? _access;

        public WtApcScreen()
        {
            AddToClassList("wt-screen--apc");
            _lock.Pressed += () => LockPressed?.Invoke();
            Add(_lock);

            _breaker = new WtSwitch("power", string.Empty, "wt-switch--row", () => BreakerSwitched?.Invoke(!_breaker.IsOn)) { name = "main-breaker" };
            _chargeMode = new WtSwitch("auto", string.Empty, "wt-switch--row", () => ChargeModeSwitched?.Invoke(!_chargeMode.IsOn)) { name = "charge-mode" };
            _chargeWord.name = "charge-state";
            _chargeBar.AddToClassList(WtParts.LineClass);

            WtFrame status = new("wt-frame--table", "charge", "POWER STATUS");
            WtRow breaker = new("power", "MAIN BREAKER");
            breaker.AddToClassList("wt-row--first");
            breaker.Add(_supply);
            breaker.Add(_supplyWord);
            breaker.Add(_breaker);
            WtRow cell = new("cells", "POWER CELL");
            cell.Add(_charge);
            cell.Add(_chargeBar);
            WtRow chargeMode = new("charge", "CHARGE MODE");
            chargeMode.Add(_chargeWord);
            chargeMode.Add(_chargeMode);
            status.Add(breaker);
            status.Add(cell);
            status.Add(chargeMode);
            Add(status);

            WtFrame channels = new("wt-frame--table", "target", "POWER CHANNELS");
            Equipment.AddToClassList("wt-row--first");
            WtRow total = new("grid", "TOTAL LOAD");
            total.Add(_load);
            channels.Add(Equipment);
            channels.Add(Lighting);
            channels.Add(Environment);
            channels.Add(total);
            Add(channels);

            StartUp("POWER CELL ......... OK", "CHANNELS ........... OK");
        }

        public WtChannel Equipment { get; } = new("equipment", "EQUIPMENT") { name = "channel-equipment" };

        public WtChannel Lighting { get; } = new("distro", "LIGHTING") { name = "channel-lighting" };

        public WtChannel Environment { get; } = new("fan", "ENVIRONMENT") { name = "channel-environment" };

        public void Show(ApcInterfaceViewModel model)
        {
            ShowUnit(model.Subtitle);
            (string status, string note, StatusTone tone) = Status(model);
            ShowStatus(status, note, tone);
            ShowLock(model);

            (string supply, StatusTone supplyTone) = Supply(model);
            _supply.Set($"{model.GridInputKw:0.0}", supplyTone);
            _supplyWord.Set(supply);
            WtParts.ApplyTone(_supplyWord, supplyTone);
            _breaker.Set(model.MainBreakerOn, model.MainBreakerOn ? "power" : "off", model.MainBreakerOn ? "ON" : "OFF");

            bool low = model.BatteryCharge <= ApcStatusDeriver.CriticalCharge;
            StatusTone cellTone = low ? StatusTone.Danger : StatusTone.Success;
            _charge.Set($"{Mathf.RoundToInt(model.BatteryCharge * 100f)}", cellTone);
            _chargeBar.Set(model.BatteryCharge, cellTone, model.BatteryState == ApcBatteryState.Charging);
            _chargeWord.Set(ChargeWord(model.BatteryState));
            WtParts.ApplyTone(_chargeWord, low && model.BatteryState == ApcBatteryState.Discharging ? StatusTone.Danger : StatusTone.Success);
            _chargeMode.Set(model.ChargeModeOn, model.ChargeModeOn ? "auto" : "off", model.ChargeModeOn ? "AUTO" : "OFF");

            ShowChannel(Equipment, model, model.EquipmentSetting, model.EquipmentOn, model.EquipmentLoadKw);
            ShowChannel(Lighting, model, model.LightingSetting, model.LightingOn, model.LightingLoadKw);
            ShowChannel(Environment, model, model.EnvironmentSetting, model.EnvironmentOn, model.EnvironmentLoadKw);
            _load.Set($"{model.LoadOutputKw:0.0}", StatusTone.Success);
        }

        private static void ShowChannel(WtChannel channel, ApcInterfaceViewModel model, ApcChannelSetting setting, bool fed, float loadKw) =>
            channel.Set(setting, fed, IsCut(model, setting, fed), loadKw);

        // Switched on but not fed, with the main breaker closed: a low cell has cut it, or the wiring is shorted.
        private static bool IsCut(ApcInterfaceViewModel model, ApcChannelSetting setting, bool fed) =>
            model.MainBreakerOn && setting != ApcChannelSetting.Off && !fed;

        private static (string Text, string Note, StatusTone Tone) Status(ApcInterfaceViewModel model)
        {
            bool cut = IsCut(model, model.EquipmentSetting, model.EquipmentOn)
                || IsCut(model, model.LightingSetting, model.LightingOn)
                || IsCut(model, model.EnvironmentSetting, model.EnvironmentOn);
            if (model.Shorted)
            {
                return ("POWER FAILURE", "WIRING SHORTED", StatusTone.Danger);
            }

            if (!model.MainBreakerOn)
            {
                return ("BREAKER OFF", "ROOM CUT OFF", StatusTone.Warning);
            }

            if (!model.EquipmentOn && !model.LightingOn && !model.EnvironmentOn)
            {
                return !cut ? ("ROOM OFF", "ALL CHANNELS OFF", StatusTone.Warning)
                    : model.BatteryCharge > 0f ? ("ROOM OFF", "LOW CELL", StatusTone.Warning)
                    : ("POWER FAILURE", "CELL EMPTY", StatusTone.Danger);
            }

            return model.State switch
            {
                ApcPowerState.Critical => ("POWER FAILURE", "CELL NEARLY EMPTY", StatusTone.Danger),
                ApcPowerState.Overload => ("ON CELL", model.GridAvailableKw > 0f ? "LOAD > SUPPLY" : "NO GRID POWER", StatusTone.Warning),
                _ => ("ROOM POWERED", cut ? "LOW CELL" : model.MultipleApcsInArea ? "SECOND APC IN ROOM" : string.Empty, StatusTone.Success),
            };
        }

        private static (string Text, StatusTone Tone) Supply(ApcInterfaceViewModel model)
        {
            if (model.GridAvailableKw <= 0f)
            {
                return ("NO EXTERNAL POWER", StatusTone.Danger);
            }

            return (model.State == ApcPowerState.Nominal ? "EXTERNAL POWER" : "LOW EXTERNAL POWER", StatusTone.Success);
        }

        private static string ChargeWord(ApcBatteryState state) => state switch
        {
            ApcBatteryState.Charged => "FULLY CHARGED",
            ApcBatteryState.Charging => "CHARGING",
            ApcBatteryState.Discharging => "DISCHARGING",
            _ => "NOT CHARGING",
        };

        private void ShowLock(ApcInterfaceViewModel model)
        {
            (bool, bool, bool) access = (model.AccessGranted, model.AccessScanning, model.AccessDenied);
            if (_access == access)
            {
                return;
            }

            _lock.Set("ENGINEERING ID", model.AccessGranted, model.AccessScanning, model.AccessDenied);
            _breaker.SetEnabled(model.AccessGranted);
            _chargeMode.SetEnabled(model.AccessGranted);
            Equipment.SetSwitchable(model.AccessGranted);
            Lighting.SetSwitchable(model.AccessGranted);
            Environment.SetSwitchable(model.AccessGranted);
            if (_access.HasValue)
            {
                Type(_lock);
            }

            _access = access;
        }
    }
}
