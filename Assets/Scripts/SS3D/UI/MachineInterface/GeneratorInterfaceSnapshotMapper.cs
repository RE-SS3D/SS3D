using SS3D.Systems.Electricity;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// The generator panel's words and colours (/tg/ <c>PortableGenerator.jsx</c>). The heat bands are its own: under 100 is
    /// what it runs at up to the third level, and past 200 it is on its way to blowing up.
    /// </summary>
    public static class GeneratorInterfaceSnapshotMapper
    {
        private const int WarmHeat = 120;

        public static GeneratorInterfaceViewModel ToViewModel(GeneratorInterfaceSnapshot snapshot)
        {
            GeneratorFuelState fuel = !snapshot.HasFuel ? GeneratorFuelState.Empty
                : snapshot.Sheets < GeneratorRules.LowSheets ? GeneratorFuelState.Low
                : GeneratorFuelState.Fine;
            bool mayStart = snapshot.Bolted && snapshot.HasFuel;
            var model = new GeneratorInterfaceViewModel
            {
                Subtitle = snapshot.Subtitle,
                Sheets = snapshot.Sheets,
                FuelPercent = Mathf.Clamp(100 * snapshot.Sheets / GeneratorRules.MaxSheets, 0, 100),
                FuelTone = fuel == GeneratorFuelState.Empty ? StatusTone.Danger
                    : fuel == GeneratorFuelState.Low ? StatusTone.Warning
                    : StatusTone.Success,
                TimeLeftText = snapshot.HasFuel ? TimeLeft(snapshot.SecondsLeft) : "Empty",
                FuelHint = snapshot.Running ? "Turn it off to take the fuel out" : "Load plasma sheets by hand",
                CanEject = !snapshot.Running && snapshot.Sheets > 0,
                Running = snapshot.Running,
                SwitchLocked = !snapshot.Running && !mayStart,
                OutputText = $"{snapshot.Level * snapshot.LevelKw:0} kW" + (snapshot.Running ? " to the grid" : " when it runs"),
                Level = snapshot.Level,
                LimiterOff = snapshot.LimiterOff,
                HeatPercent = Mathf.Clamp(100 * snapshot.Heat / GeneratorRules.BlowUpHeat, 0, 100),
                HeatTone = HeatTone(snapshot.Heat),
                HeatText = snapshot.Heat == 0 ? "Cold"
                    : snapshot.Heat < WarmHeat ? "Normal"
                    : snapshot.Heat < GeneratorRules.HotHeat ? "Hot"
                    : "Overheating",
                HeatHint = snapshot.LimiterOff
                    ? "Limiter out: level 5 overheats it until it explodes"
                    : string.Empty,
            };

            ShowChip(model, snapshot);
            return model;
        }

        public static StatusTone HeatTone(int heat) =>
            heat < WarmHeat ? StatusTone.Success : heat < GeneratorRules.HotHeat ? StatusTone.Warning : StatusTone.Danger;

        /// <summary>"45 min left", and seconds under two minutes.</summary>
        public static string TimeLeft(int seconds) => seconds < 120 ? $"{seconds} s left" : $"{seconds / 60} min left";

        private static void ShowChip(GeneratorInterfaceViewModel model, GeneratorInterfaceSnapshot snapshot)
        {
            if (snapshot.Heat >= GeneratorRules.HotHeat)
                Chip(model, "HOT", "Overheating", snapshot.Running ? "Lower the power or turn it off" : "Cooling down", StatusTone.Danger);
            else if (snapshot.Running)
                Chip(model, "ON", "Running", model.TimeLeftText, model.FuelTone);
            else if (!snapshot.Bolted)
                Chip(model, "OFF", "Loose", "Wrench it to the floor first", StatusTone.Warning);
            else if (!snapshot.HasFuel)
                Chip(model, "OFF", "No fuel", "Load plasma sheets", StatusTone.Danger);
            else
                Chip(model, "OFF", "Off", "Ready to start", StatusTone.Warning);
        }

        private static void Chip(GeneratorInterfaceViewModel model, string badge, string headline, string subline, StatusTone tone)
        {
            model.StatusBadgeText = badge;
            model.StatusHeadline = headline;
            model.StatusSubline = subline;
            model.StatusTone = tone;
        }
    }
}
