using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    public static class CanisterInterfaceSnapshotMapper
    {
        public static CanisterInterfaceViewModel ToViewModel(CanisterInterfaceSnapshot snapshot)
        {
            var scenario = (CanisterScenario)snapshot.Scenario;
            var model = new CanisterInterfaceViewModel
            {
                Scenario = scenario,
                ModelLabel = snapshot.ModelLabel,
                DeviceTitle = snapshot.DeviceTitle,
                Subtitle = snapshot.Subtitle,
                ValveOpen = snapshot.ValveOpen,
                ControlsLocked = scenario == CanisterScenario.Burst,
                ReleasePressureKpa = Mathf.RoundToInt(snapshot.ReleasePressureKpa),
                TankLabel = scenario == CanisterScenario.Burst ? "Tank" : $"Tank · limit {snapshot.LimitKpa:F0}",
                TankPressureText = $"{snapshot.TankPressureKpa:F1} kPa",
                RoomPressureText = $"{snapshot.RoomPressureKpa:F1} kPa",
                ContentsText = string.IsNullOrEmpty(snapshot.Contents) ? "Empty" : snapshot.Contents,
                FooterText = $"SS3D Atmospherics — Model {snapshot.DeviceTitle}",
            };

            string holes = snapshot.Holes == 1 ? "1 hole" : $"{snapshot.Holes} holes";
            switch (scenario)
            {
                case CanisterScenario.Burst:
                    Set(model, "BURST", "Casing Burst", "The tank split open and emptied into the room.", StatusTone.Danger);
                    model.TankTone = StatusTone.Danger;
                    model.FlowStatusText = "Nothing left";
                    break;
                case CanisterScenario.Straining:
                    Set(model, "OVER LIMIT", "Casing Straining", "Over its pressure limit. Open the valve or cool it before it bursts.",
                        StatusTone.Danger);
                    model.TankTone = StatusTone.Danger;
                    model.FlowGlyph = snapshot.ValveOpen || snapshot.LeakFlow > 0f ? "→" : model.FlowGlyph;
                    model.FlowStatusText = snapshot.LeakFlow > 0f ? "Leaking" : snapshot.ValveOpen ? "Flowing into the room" : model.FlowStatusText;
                    break;
                case CanisterScenario.NearLimit:
                    Set(model, "HIGH PRESSURE", "Casing Groaning", "Close to its pressure limit. Open the valve or cool it.",
                        StatusTone.Warning);
                    model.TankTone = StatusTone.Warning;
                    model.FlowGlyph = snapshot.ValveOpen ? "→" : model.FlowGlyph;
                    model.FlowStatusText = snapshot.ValveOpen ? "Flowing into the room" : model.FlowStatusText;
                    break;
                case CanisterScenario.Leaking:
                    Set(model, "LEAKING", "Casing Breached",
                        snapshot.Holes > 0 ? $"Gas escaping through {holes} in the casing." : "Gas seeping from the damaged casing.",
                        StatusTone.Danger);
                    model.FlowGlyph = "→";
                    model.FlowTone = StatusTone.Danger;
                    model.FlowStatusText = snapshot.ValveOpen ? "Leaking and releasing" : "Leaking";
                    model.FlowStatusTone = StatusTone.Danger;
                    break;
                case CanisterScenario.Releasing:
                    Set(model, "OPEN", "Releasing", "Valve open — filling the room to the release pressure.", StatusTone.Warning);
                    model.FlowGlyph = "→";
                    model.FlowTone = StatusTone.Warning;
                    model.FlowStatusText = "Flowing into the room";
                    model.FlowStatusTone = StatusTone.Warning;
                    break;
                case CanisterScenario.Empty:
                    Set(model, "EMPTY", "Tank Empty", "Nothing left to release.", StatusTone.Info);
                    model.TankTone = StatusTone.Warning;
                    break;
                default:
                    Set(model, snapshot.ValveOpen ? "OPEN" : "SEALED", "Holding Pressure",
                        snapshot.ValveOpen ? "Valve open — the room is at the release pressure." : "Valve shut — nothing escaping.",
                        StatusTone.Success);
                    break;
            }

            return model;
        }

        private static void Set(CanisterInterfaceViewModel model, string badge, string headline, string subline, StatusTone tone)
        {
            model.StatusBadgeText = badge;
            model.StatusHeadline = headline;
            model.StatusSubline = subline;
            model.StatusTone = tone;
        }
    }
}
