using SS3D.Systems.Electricity;

namespace SS3D.UI.MachineInterface
{
    public class ApcInterfaceViewModel : IMachineInterfaceViewModel, IAccessGatedInterfaceViewModel
    {
        public string Title { get; set; } = "APC";

        public string ModelLabel { get; set; } = "APC-7 · area power controller";

        public string Subtitle { get; set; } = ApcInterfaceSnapshotMapper.UnassignedSubtitle;

        public string ConnectionStatus { get; set; } = MachineStatusLine.NoGridFeed;

        public bool ChassisPowerOk { get; set; } = true;

        public ApcPowerState State { get; set; } = ApcPowerState.Nominal;

        public float GridInputKw { get; set; }

        /// <summary>What the grid could give the room, however little of it the room draws.</summary>
        public float GridAvailableKw { get; set; }

        public float LoadOutputKw { get; set; }

        public float BatteryCharge { get; set; } = 1f;

        public ApcBatteryState BatteryState { get; set; } = ApcBatteryState.Charged;

        public ApcChannelSetting LightingSetting { get; set; } = ApcChannelSetting.Auto;
        public ApcChannelSetting EquipmentSetting { get; set; } = ApcChannelSetting.Auto;
        public ApcChannelSetting EnvironmentSetting { get; set; } = ApcChannelSetting.Auto;

        /// <summary>Its power wiring is shorted: nothing is fed, whatever the switches say.</summary>
        public bool Shorted { get; set; }

        public bool MainBreakerOn { get; set; } = true;
        public bool ChargeModeOn { get; set; } = true;

        /// <summary>Whether each channel is fed now, which a low cell or the main breaker can make differ from its switch.</summary>
        public bool LightingOn { get; set; } = true;

        public bool EquipmentOn { get; set; } = true;

        public bool EnvironmentOn { get; set; } = true;

        /// <summary>The channels a low cell cuts while they are on Auto.</summary>
        public ApcControlFlags Shed { get; set; }

        public float LightingLoadKw { get; set; }

        public float EquipmentLoadKw { get; set; }

        public float EnvironmentLoadKw { get; set; }

        public bool MultipleApcsInArea { get; set; }

        public bool AccessGranted { get; set; }

        public bool AccessScanning { get; set; }

        public bool AccessDenied { get; set; }

        /// <summary>Works out which channels are fed from the switches, as the server does, for a press it hasn't answered yet.</summary>
        public void PredictFed()
        {
            LightingOn = Feeds(LightingSetting, ApcControlFlags.Lighting);
            EquipmentOn = Feeds(EquipmentSetting, ApcControlFlags.Equipment);
            EnvironmentOn = Feeds(EnvironmentSetting, ApcControlFlags.Environment);
        }

        private bool Feeds(ApcChannelSetting setting, ApcControlFlags channel) =>
            MainBreakerOn && !Shorted && (default(ApcBreakers).With(channel, setting).Feeding(Shed) & channel) != 0;

        public static ApcInterfaceViewModel CreateNominal()
        {
            return new ApcInterfaceViewModel
            {
                State = ApcPowerState.Nominal,
                GridInputKw = 4.8f,
                GridAvailableKw = 14f,
                LoadOutputKw = 4.8f,
                BatteryCharge = 0.98f,
                BatteryState = ApcBatteryState.Charging,
                LightingLoadKw = 0.6f,
                EquipmentLoadKw = 2.9f,
                EnvironmentLoadKw = 1.3f,
            };
        }

        public static ApcInterfaceViewModel CreateOverload()
        {
            return new ApcInterfaceViewModel
            {
                State = ApcPowerState.Overload,
                GridInputKw = 3.0f,
                GridAvailableKw = 3.0f,
                LoadOutputKw = 4.8f,
                BatteryCharge = 0.41f,
                BatteryState = ApcBatteryState.Discharging,
                LightingLoadKw = 0.6f,
                EquipmentLoadKw = 2.9f,
                EnvironmentLoadKw = 1.3f,
            };
        }

        public static ApcInterfaceViewModel CreateCritical()
        {
            return new ApcInterfaceViewModel
            {
                State = ApcPowerState.Critical,
                ChassisPowerOk = false,
                GridInputKw = 0f,
                LoadOutputKw = 2.1f,
                BatteryCharge = 0.06f,
                BatteryState = ApcBatteryState.Discharging,
                LightingOn = false,
                EquipmentOn = false,
                EnvironmentOn = true,
                LightingLoadKw = 0f,
                EquipmentLoadKw = 0f,
                EnvironmentLoadKw = 2.1f,
            };
        }
    }
}
