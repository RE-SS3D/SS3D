using SS3D.Systems.Electricity;

namespace SS3D.UI.MachineInterface
{
    public static class ApcInterfaceSnapshotMapper
    {
        public const string UnassignedSubtitle = "No assigned room";

        public static ApcInterfaceViewModel ToViewModel(ApcInterfaceSnapshot snapshot)
        {
            return new ApcInterfaceViewModel
            {
                Title = snapshot.Title,
                ConnectionStatus = MachineStatusLine.GridFeed(snapshot.GridInputKw > 0f),
                Subtitle = string.IsNullOrEmpty(snapshot.AreaName) ? UnassignedSubtitle : snapshot.AreaName,
                State = (ApcPowerState)snapshot.PowerState,
                ChassisPowerOk = snapshot.PowerState != (byte)ApcPowerState.Critical,
                GridInputKw = snapshot.GridInputKw,
                GridAvailableKw = snapshot.GridAvailableKw,
                LoadOutputKw = snapshot.LoadOutputKw,
                BatteryCharge = snapshot.BatteryCharge,
                BatteryState = (ApcBatteryState)snapshot.BatteryState,
                LightingSetting = snapshot.Breakers.SettingOf(ApcControlFlags.Lighting),
                EquipmentSetting = snapshot.Breakers.SettingOf(ApcControlFlags.Equipment),
                EnvironmentSetting = snapshot.Breakers.SettingOf(ApcControlFlags.Environment),
                LightingOn = (snapshot.Powered & ApcControlFlags.Lighting) != 0,
                EquipmentOn = (snapshot.Powered & ApcControlFlags.Equipment) != 0,
                EnvironmentOn = (snapshot.Powered & ApcControlFlags.Environment) != 0,
                Shed = snapshot.Shed,
                Shorted = snapshot.Shorted,
                MainBreakerOn = snapshot.MainBreakerOn,
                ChargeModeOn = snapshot.ChargeModeOn,
                LightingLoadKw = snapshot.LightingLoadKw,
                EquipmentLoadKw = snapshot.EquipmentLoadKw,
                EnvironmentLoadKw = snapshot.EnvironmentLoadKw,
                MultipleApcsInArea = snapshot.MultipleApcsInArea,
                AccessGranted = snapshot.AccessGranted,
                AccessScanning = snapshot.AccessScanning,
                AccessDenied = snapshot.AccessDenied,
            };
        }
    }
}
