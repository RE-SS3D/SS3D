using SS3D.UI.MachineInterface.Bindings;
using SS3D.UI.MachineInterface.Components;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.WardTakahashi
{
    /// <summary>
    /// The SMES's screen as a Ward-Takahashi terminal: an old phosphor operating system with the same readings and
    /// controls as the standard screen, stacked as SS13 has them. It goes inside the usual device shell. What never
    /// changes is dim; what the machine is doing now is large, near white and glows.
    /// </summary>
    [UxmlElement]
    public partial class WtSmesScreen : VisualElement
    {
        private readonly Label _unit;
        private readonly VisualElement _status;
        private readonly VisualElement _statusIcon = WtParts.Icon("ok");
        private readonly WtGlowText _statusText = new("wt-status__text");
        private readonly Label _note;
        private readonly WtCellBank _cells = new();
        private readonly WtReading _charge = new("%");
        private readonly VisualElement _trend;
        private readonly VisualElement _trendIcon = WtParts.Icon("steady");
        private readonly WtGlowText _trendText = new("wt-charge__word");
        private string _statusIconName = "ok";
        private string _trendIconName = "steady";

        public WtSmesScreen()
        {
            AddToClassList("wt-screen");

            VisualElement top = WtParts.Box("wt-top");
            WtLogo logo = new();
            logo.AddToClassList("wt-top__logo");
            logo.AddToClassList(WtParts.LineClass);
            _unit = WtParts.Text(string.Empty, "wt-top__unit", "wt-dim", WtParts.LineClass);
            top.Add(logo);
            top.Add(WtParts.Text("WARD-TAKAHASHI", "wt-top__brand", WtParts.TitleClass, WtParts.LineClass));
            top.Add(WtParts.Text("PWR-OS 2.1", "wt-dim", WtParts.LineClass));
            top.Add(_unit);
            top.Add(WtParts.Box("wt-top__rule"));
            Add(top);

            _status = WtParts.Box("wt-status");
            _statusIcon.AddToClassList(WtParts.LineClass);
            Label cursor = WtParts.Text("_", "wt-status__cursor", WtParts.TitleClass);
            _note = WtParts.Text(string.Empty, "wt-status__note", WtParts.LineClass);
            _status.Add(_statusIcon);
            _status.Add(WtParts.Text("STATUS", "wt-status__label", WtParts.LineClass));
            _status.Add(_statusText);
            _status.Add(cursor);
            _status.Add(_note);
            Add(_status);

            WtFrame bank = new("wt-frame--cells", "cells", "CELL BANK");
            VisualElement charge = WtParts.Box("wt-charge");
            _trend = WtParts.Box("wt-charge__trend", WtParts.LineClass);
            _trend.Add(_trendIcon);
            _trend.Add(_trendText);
            charge.Add(_charge);
            charge.Add(WtParts.Text("CHARGE", "wt-charge__label", "wt-dim", WtParts.LineClass));
            charge.Add(_trend);
            bank.Add(_cells);
            bank.Add(charge);
            Add(bank);

            Add(Console);
            WtBootScreen boot = new();
            Add(boot);

            WtTyping typing = new(this);
            boot.Finished += () => typing.Play(this);
            Console.Swapped += () => typing.Play(Console);
            schedule.Execute(() => cursor.visible = !cursor.visible).Every(530);
        }

        public WtConsole Console { get; } = new();

        public void Show(SmesInterfaceViewModel model)
        {
            StatusTone tone = SmesUnitBinderHelpers.GetStatusTone(model.State);
            _unit.text = model.Subtitle.ToUpperInvariant();
            _statusText.Text = model.State switch
            {
                SmesPowerState.Fault => "OFFLINE",
                SmesPowerState.Overload => "OVERLOAD RISK",
                SmesPowerState.Degraded => "ON RESERVE",
                _ => "NOMINAL",
            };
            _note.text = model.ConnectionStateText.ToUpperInvariant();
            WtParts.ApplyTone(_status, tone);
            WtParts.SetIcon(_statusIcon, ref _statusIconName, tone switch
            {
                StatusTone.Danger => "danger",
                StatusTone.Warning => "warn",
                _ => "ok",
            });

            StatusTone chargeTone = SmesUnitBinderHelpers.GetChargeTone(model.ChargePct);
            _cells.Set(model.ChargePct, chargeTone, model.InputActive || model.OutputActive);
            _charge.Set($"{Mathf.RoundToInt(model.ChargePct * 100f)}", chargeTone);
            _trendText.Text = SmesUnitBinderHelpers.GetTrendText(model.ChargeTrend).ToUpperInvariant();
            WtParts.ApplyTone(_trend, chargeTone);
            WtParts.SetIcon(_trendIcon, ref _trendIconName, model.ChargeTrend == SmesChargeTrend.Steady ? "steady" : "down");

            StatusTone inputTone = SmesUnitBinderHelpers.GetInputTone(model);
            StatusTone outputTone = SmesUnitBinderHelpers.GetOutputTone(model);
            Console.Input.Set(model.InputEnabled, model.InputActive, InputState(model, inputTone), model.InputCurrentKw, model.InputMaxKw, inputTone);
            Console.Output.Set(model.OutputEnabled, model.OutputActive, OutputState(model, outputTone), model.OutputCurrentKw, model.OutputMaxKw, outputTone);
            Console.SetAccess(model.AccessGranted, model.AccessScanning, model.AccessDenied);
        }

        private static string InputState(SmesInterfaceViewModel model, StatusTone tone)
        {
            if (!model.InputEnabled)
            {
                return "OFF";
            }

            if (model.InputActive)
            {
                return "CHARGING";
            }

            return tone == StatusTone.Danger ? "NO SOURCE" : "IDLE";
        }

        private static string OutputState(SmesInterfaceViewModel model, StatusTone tone)
        {
            if (!model.OutputEnabled)
            {
                return "OFF";
            }

            if (model.OutputActive)
            {
                return tone == StatusTone.Warning ? "OVERDRAWN" : "SUPPLYING";
            }

            return "IDLE";
        }
    }
}
