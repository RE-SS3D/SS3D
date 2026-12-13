using System.Collections.Generic;
using SS3D.Systems.Electricity;

namespace SS3D.UI.MachineInterface
{
    public static class ApcInterfaceSnapshotMapper
    {
        public const string UnassignedSubtitle = "No assigned room";

        public static ApcInterfaceViewModel ToViewModel(ApcInterfaceSnapshot snapshot)
        {
            ApcInterfaceViewModel model = new()
            {
                Title = snapshot.Title,
                ConnectionStatus = MachineStatusLine.GridFeed(snapshot.GridInputKw > 0f),
                Subtitle = string.IsNullOrEmpty(snapshot.AreaName) ? UnassignedSubtitle : snapshot.AreaName,
                State = (ApcPowerState)snapshot.PowerState,
                GridInputKw = snapshot.GridInputKw,
                LoadOutputKw = snapshot.LoadOutputKw,
                BatteryCharge = snapshot.BatteryCharge,
                BatteryStateText = GetBatteryStateText((ApcBatteryState)snapshot.BatteryState),
                BatteryEtaText = "—",
                LightingSetting = snapshot.Breakers.SettingOf(ApcControlFlags.Lighting),
                EquipmentSetting = snapshot.Breakers.SettingOf(ApcControlFlags.Equipment),
                EnvironmentSetting = snapshot.Breakers.SettingOf(ApcControlFlags.Environment),
                LightingOn = (snapshot.Powered & ApcControlFlags.Lighting) != 0,
                EquipmentOn = (snapshot.Powered & ApcControlFlags.Equipment) != 0,
                EnvironmentOn = (snapshot.Powered & ApcControlFlags.Environment) != 0,
                MainBreakerOn = snapshot.MainBreakerOn,
                ChargeModeOn = snapshot.ChargeModeOn,
                LightingLoadKw = snapshot.LightingLoadKw,
                EquipmentLoadKw = snapshot.EquipmentLoadKw,
                EnvironmentLoadKw = snapshot.EnvironmentLoadKw,
                Diagnostics = BuildDiagnostics(snapshot),
                AccessGranted = snapshot.AccessGranted,
                AccessScanning = snapshot.AccessScanning,
                AccessDenied = snapshot.AccessDenied,
            };

            ApplyStatusCopy(model, (ApcBatteryState)snapshot.BatteryState);
            return model;
        }

        private static List<DiagnosticLine> BuildDiagnostics(ApcInterfaceSnapshot snapshot)
        {
            List<DiagnosticLine> lines = new(snapshot.DiagnosticCount);
            for (int i = 0; i < snapshot.DiagnosticCount; i++)
            {
                ApcDiagnosticSnapshot diagnostic = GetDiagnostic(snapshot, i);
                lines.Add(new DiagnosticLine(
                    diagnostic.Glyph,
                    diagnostic.Text,
                    (StatusTone)diagnostic.Tone));
            }

            return lines;
        }

        private static ApcDiagnosticSnapshot GetDiagnostic(ApcInterfaceSnapshot snapshot, int index)
        {
            return index switch
            {
                0 => snapshot.Diagnostic0,
                1 => snapshot.Diagnostic1,
                2 => snapshot.Diagnostic2,
                3 => snapshot.Diagnostic3,
                4 => snapshot.Diagnostic4,
                5 => snapshot.Diagnostic5,
                _ => default,
            };
        }

        private static string GetBatteryStateText(ApcBatteryState state)
        {
            return state switch
            {
                ApcBatteryState.Discharging => "DISCHARGING",
                ApcBatteryState.Critical => "CRITICAL",
                ApcBatteryState.Missing => "NO CELL",
                ApcBatteryState.Charging => "CHARGING",
                ApcBatteryState.NotCharging => "NOT CHARGING",
                _ => "CHARGED",
            };
        }

        private static void ApplyStatusCopy(ApcInterfaceViewModel model, ApcBatteryState batteryState)
        {
            if (batteryState == ApcBatteryState.Missing)
            {
                model.StatusHeadline = "NO POWER CELL";
                model.StatusExplanation = "Nothing is powered until a cell is fitted.";
                model.HeaderReadout = "NO CELL";
                model.ChassisPowerOk = false;
                return;
            }

            switch (model.State)
            {
                case ApcPowerState.Critical:
                {
                    model.StatusHeadline = "POWER FAILURE";
                    model.StatusExplanation = "No grid input detected.";
                    model.HeaderReadout = "NO GRID INPUT";
                    model.ChassisPowerOk = false;
                    break;
                }

                case ApcPowerState.Overload:
                {
                    model.StatusHeadline = "GRID OVERLOAD";
                    model.StatusExplanation = "Grid supply below connected load.";
                    model.HeaderReadout = "LOAD EXCEEDS SUPPLY";
                    break;
                }

                default:
                {
                    model.StatusHeadline = "ROOM POWERED";
                    model.StatusExplanation = "Grid supply meets connected load.";
                    model.HeaderReadout = "GRID FEED NOMINAL";
                    break;
                }
            }
        }
    }
}
