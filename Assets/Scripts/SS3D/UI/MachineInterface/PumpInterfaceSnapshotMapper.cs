using SS3D.Systems.Atmospherics.Pipes;

namespace SS3D.UI.MachineInterface
{
    public static class PumpInterfaceSnapshotMapper
    {
        private const float MolesPerSecondToLitersPerSecond = 22.414f;

        public static PumpInterfaceViewModel ToViewModel(PumpInterfaceSnapshot snapshot)
        {
            PumpScenario scenario = (PumpScenario)snapshot.Scenario;
            PumpInterfaceViewModel model = scenario switch
            {
                PumpScenario.Pumping => PumpInterfaceViewModel.CreatePumping(),
                PumpScenario.Starved => PumpInterfaceViewModel.CreateStarved(),
                PumpScenario.Fault => PumpInterfaceViewModel.CreateFault(),
                _ => PumpInterfaceViewModel.CreateIdle(),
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
            model.Regulation = (PumpRegulation)snapshot.Regulation;
            model.TargetOutletPressureKpa = snapshot.TargetOutletPressureKpa;
            model.TargetLitresPerSecond = snapshot.TargetLitresPerSecond;
            model.FooterText = $"SS3D Atmospherics — Model {snapshot.DeviceTitle}";

            if (model.Regulation == PumpRegulation.Temperature)
                return ThermalViewModel(snapshot, model);

            model.InletPressureText = $"{snapshot.InletPressureKpa:F1} kPa";
            model.OutletPressureText = $"{snapshot.OutletPressureKpa:F1} kPa";

            if (snapshot.InletPressureKpa < 20f)
            {
                model.InletTone = StatusTone.Warning;
            }

            if (snapshot.OutletPressureKpa > snapshot.TargetOutletPressureKpa && snapshot.TargetOutletPressureKpa > 0)
            {
                model.OutletTone = StatusTone.Danger;
            }

            if (scenario is PumpScenario.Pumping or PumpScenario.Starved)
            {
                float litersPerSecond = snapshot.FlowMolesPerSecond * MolesPerSecondToLitersPerSecond;
                string flowQualifier = scenario == PumpScenario.Starved ? "Restricted" : "Flowing";
                model.FlowStatusText = $"{flowQualifier} — {litersPerSecond:F1} L/s";
                model.FlowStatusTone = scenario == PumpScenario.Starved ? StatusTone.Warning : StatusTone.Success;
                model.FlowGlyph = "→";
                model.FlowTone = model.FlowStatusTone;
            }
            else if (scenario == PumpScenario.Fault)
            {
                float litersPerSecond = snapshot.FlowMolesPerSecond * MolesPerSecondToLitersPerSecond;
                if (litersPerSecond > 0f)
                {
                    model.FlowStatusText = $"Uncontrolled — {litersPerSecond:F1} L/s";
                }
            }
            else if (!snapshot.Powered)
            {
                model.StatusSubline = model.Regulation == PumpRegulation.None
                    ? "Closed — no throughput."
                    : "Powered off — no throughput.";
                model.FlowStatusText = "No flow";
            }
            else if (!snapshot.Connected)
            {
                model.ConnectionStatus = "NO PIPE CONNECTION";
                model.StatusSubline = "Awaiting pipe network link.";
                model.FlowStatusText = "No flow";
            }
            else if (model.Regulation == PumpRegulation.None)
            {
                model.StatusSubline = "Open — both sides at the same pressure.";
                model.FlowStatusText = "No flow";
            }
            else if (model.Regulation == PumpRegulation.OutletPressure
                && !AtmosPumpController.ShouldPumpToOutlet(snapshot.OutletPressureKpa, snapshot.TargetOutletPressureKpa))
            {
                model.StatusSubline = "Outlet at or above target — pump holding.";
                model.FlowStatusText = "No flow";
            }

            return model;
        }

        /// <summary>
        /// A freezer or heater on the pump's panel: the line's temperature against the target, both in kelvin (carried in
        /// the inlet and target pressure fields).
        /// </summary>
        private static PumpInterfaceViewModel ThermalViewModel(PumpInterfaceSnapshot snapshot, PumpInterfaceViewModel model)
        {
            model.FooterText = $"SS3D Atmospherics — {snapshot.DeviceTitle}";
            model.InletPressureText = snapshot.Connected ? PumpInterfaceViewModel.TemperatureText(snapshot.InletPressureKpa, 1) : "—";
            model.OutletPressureText = PumpInterfaceViewModel.TemperatureText(snapshot.TargetOutletPressureKpa, 0);
            model.StatusHeadline = snapshot.DeviceTitle;
            if (!snapshot.Powered)
            {
                model.StatusSubline = "Powered off.";
                model.FlowStatusText = "Off";
            }
            else if (!snapshot.Connected)
            {
                model.ConnectionStatus = "NO PIPE CONNECTION";
                model.StatusSubline = "Lay a pipe to the port at its back.";
                model.FlowStatusText = "No line";
            }
            else if ((PumpScenario)snapshot.Scenario == PumpScenario.Pumping)
            {
                bool heating = snapshot.TargetOutletPressureKpa > snapshot.InletPressureKpa;
                model.StatusSubline = heating ? "Heating the line." : "Cooling the line.";
                model.FlowStatusText = heating ? "Heating" : "Cooling";
                model.FlowStatusTone = StatusTone.Success;
                model.FlowGlyph = "→";
                model.FlowTone = StatusTone.Success;
            }
            else
            {
                model.StatusSubline = "The line is at its target.";
                model.FlowStatusText = "At target";
            }

            return model;
        }
    }
}
