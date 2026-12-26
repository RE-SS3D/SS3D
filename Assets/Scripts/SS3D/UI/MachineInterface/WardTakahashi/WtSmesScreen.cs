using SS3D.UI.MachineInterface.Bindings;
using SS3D.UI.MachineInterface.Components;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.WardTakahashi
{
    /// <summary>The SMES's screen: its readings and controls stacked as SS13 has them.</summary>
    [UxmlElement]
    public partial class WtSmesScreen : WtTerminal
    {
        private readonly WtCellBank _cells = new();
        private readonly WtReading _charge = new("%");
        private readonly VisualElement _trend;
        private readonly VisualElement _trendIcon = WtParts.Icon("steady");
        private readonly WtGlowText _trendText = new("wt-charge__word");
        private string _trendIconName = "steady";

        public WtSmesScreen()
        {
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
            StartUp("CELL BANK .......... OK", "POWER BUS .......... OK");
            Console.Swapped += () => Type(Console);
        }

        public WtConsole Console { get; } = new();

        public void Show(SmesInterfaceViewModel model)
        {
            ShowUnit(model.Subtitle);
            string status = model.State switch
            {
                SmesPowerState.Fault => "OFFLINE",
                SmesPowerState.Overload => "OVERLOAD RISK",
                SmesPowerState.Degraded => "ON RESERVE",
                _ => "NOMINAL",
            };
            ShowStatus(status, model.ConnectionStateText.ToUpperInvariant(), SmesUnitBinderHelpers.GetStatusTone(model.State));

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
