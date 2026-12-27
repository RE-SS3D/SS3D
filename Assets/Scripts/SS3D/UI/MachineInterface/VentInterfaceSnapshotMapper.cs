using SS3D.Systems.Atmospherics.Pipes;

namespace SS3D.UI.MachineInterface
{
    public static class VentInterfaceSnapshotMapper
    {
        public static VentInterfaceViewModel ToViewModel(VentInterfaceSnapshot snapshot)
        {
            VentScenario scenario = (VentScenario)snapshot.Scenario;
            VentInterfaceViewModel model = scenario switch
            {
                VentScenario.Pressurizing => VentInterfaceViewModel.CreatePressurizing(),
                VentScenario.Depressurizing => VentInterfaceViewModel.CreateDepressurizing(),
                VentScenario.Fault => VentInterfaceViewModel.CreateFault(),
                _ => VentInterfaceViewModel.CreateIdle(),
            };

            model.Title = snapshot.Title;
            model.ModelLabel = snapshot.ModelLabel;
            model.DeviceTitle = snapshot.DeviceTitle;
            model.Subtitle = snapshot.Subtitle;
            model.ChassisPowerOk = snapshot.PowerOk;
            model.Powered = snapshot.Powered;
            model.AccessGranted = snapshot.AccessGranted;
            model.AccessScanning = snapshot.AccessScanning;
            model.AccessDenied = snapshot.AccessDenied;
            model.TargetPressureKpa = snapshot.TargetPressureKpa;
            model.ChecksRoom = snapshot.ChecksRoom;
            model.ChecksLine = snapshot.ChecksLine;
            model.LineMinimumKpa = snapshot.LineMinimumKpa;
            model.Overclocked = snapshot.Overclocked;
            model.FanWearPercent = snapshot.FanWearPercent;
            model.FanBroken = snapshot.FanBroken;
            model.ExternalPressureText = $"{snapshot.RoomPressureKpa:F1} kPa";
            model.InternalPressureText = $"{snapshot.LinePressureKpa:F1} kPa";
            model.ExternalTone = snapshot.RoomPressureKpa < AirAlarmConstants.LowPressureKpa
                || snapshot.RoomPressureKpa > AirAlarmConstants.HighPressureKpa
                ? StatusTone.Warning
                : StatusTone.Success;

            if (scenario == VentScenario.Idle)
            {
                model.StatusSubline = !snapshot.Powered ? "Vent off."
                    : snapshot.ChecksRoom && snapshot.RoomPressureKpa >= snapshot.TargetPressureKpa - 1f ? "Pressure equalized."
                    : snapshot.ChecksLine && snapshot.LinePressureKpa > 0f && snapshot.LinePressureKpa <= snapshot.LineMinimumKpa + 1f ? "Pipe at its minimum."
                    : "No flow from pipe network.";

                // Overclocking only lifts the 50 atmospheres: a vent that waits at a check wears its fan for nothing.
                if (snapshot.Overclocked && snapshot.Powered && snapshot.Connected)
                    model.StatusSubline += " The fan still wears.";
            }

            if (snapshot.FanBroken && snapshot.PowerOk)
                model.StatusSubline = "Fan broken. Repair it with a screwdriver.";

            if (!snapshot.Connected && scenario is VentScenario.Pressurizing or VentScenario.Depressurizing)
            {
                model.ConnectionStatus = "NO PIPE CONNECTION";
            }

            return model;
        }
    }
}
