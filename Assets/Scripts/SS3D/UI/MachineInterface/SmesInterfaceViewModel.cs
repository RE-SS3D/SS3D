namespace SS3D.UI.MachineInterface
{
    public class SmesInterfaceViewModel : IMachineInterfaceViewModel, IAccessGatedInterfaceViewModel
    {
        public string Title { get; set; } = "SMES · ENERGY STORAGE";

        public string ModelLabel { get; set; } = "SMES-02";

        public string DeviceTitle { get; set; } = "SMES";

        public const string DefaultDeviceKind = "Substation Storage Bank";

        public string Subtitle { get; set; } = DefaultDeviceKind;

        public string ConnectionStatus { get; set; } = MachineStatusLine.NoGridFeed;

        public string FooterText { get; set; } = "SS3D Superconducting Magnetic Energy Storage — Model SMES-02";

        public bool ChassisPowerOk { get; set; } = true;

        public SmesPowerState State { get; set; } = SmesPowerState.Nominal;

        public string StatusBadgeText { get; set; } = "ONLINE";

        public string ExteriorStatusWord { get; set; } = "Online";

        public float ChargePct { get; set; } = 1f;

        public SmesChargeTrend ChargeTrend { get; set; } = SmesChargeTrend.Steady;

        public string ExteriorInputWord { get; set; } = "AVAILABLE";

        public string ExteriorOutputWord { get; set; } = "ACTIVE";

        public string ConnectionStateText { get; set; } = "";

        public float InputCurrentKw { get; set; }

        public float OutputCurrentKw { get; set; }

        public float InputMaxKw { get; set; } = 10f;

        public float OutputMaxKw { get; set; } = 10f;

        public bool InputEnabled { get; set; } = true;

        public bool OutputEnabled { get; set; } = true;

        public bool InputActive { get; set; }

        public bool OutputActive { get; set; }

        public bool AccessGranted { get; set; }

        public bool AccessScanning { get; set; }

        public bool AccessDenied { get; set; }

        public static SmesInterfaceViewModel CreateNominal()
        {
            return new SmesInterfaceViewModel
            {
                State = SmesPowerState.Nominal,
                StatusBadgeText = "ONLINE",
                ExteriorStatusWord = "Online",
                ChargePct = 0.72f,
                ChargeTrend = SmesChargeTrend.Steady,
                InputCurrentKw = 3.2f,
                OutputCurrentKw = 4.1f,
                InputMaxKw = 10f,
                OutputMaxKw = 10f,
                InputEnabled = true,
                OutputEnabled = true,
                InputActive = true,
                OutputActive = true,
                ConnectionStateText = "",
            };
        }

        public static SmesInterfaceViewModel CreateDegraded()
        {
            return new SmesInterfaceViewModel
            {
                State = SmesPowerState.Degraded,
                StatusBadgeText = "DEGRADED",
                ExteriorStatusWord = "On Reserve",
                ChargePct = 0.54f,
                ChargeTrend = SmesChargeTrend.Draining,
                InputCurrentKw = 0f,
                OutputCurrentKw = 3.8f,
                InputEnabled = true,
                OutputEnabled = true,
                InputActive = false,
                OutputActive = true,
                ConnectionStateText = "Input down",
            };
        }

        public static SmesInterfaceViewModel CreateOverload()
        {
            return new SmesInterfaceViewModel
            {
                State = SmesPowerState.Overload,
                StatusBadgeText = "OVERLOAD",
                ExteriorStatusWord = "Overload Risk",
                ChargePct = 0.38f,
                ChargeTrend = SmesChargeTrend.DrainingFast,
                InputCurrentKw = 2.4f,
                OutputCurrentKw = 5.8f,
                InputEnabled = true,
                OutputEnabled = true,
                InputActive = true,
                OutputActive = true,
                ConnectionStateText = "Draw > input",
            };
        }

        public static SmesInterfaceViewModel CreateFault()
        {
            return new SmesInterfaceViewModel
            {
                State = SmesPowerState.Fault,
                StatusBadgeText = "FAULT",
                ExteriorStatusWord = "Offline",
                ChassisPowerOk = false,
                ChargePct = 0.04f,
                ChargeTrend = SmesChargeTrend.Critical,
                InputCurrentKw = 0f,
                OutputCurrentKw = 0f,
                InputEnabled = false,
                OutputEnabled = false,
                InputActive = false,
                OutputActive = false,
                ConnectionStateText = "Shut down",
            };
        }
    }
}
