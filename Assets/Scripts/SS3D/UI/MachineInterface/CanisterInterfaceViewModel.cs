namespace SS3D.UI.MachineInterface
{
    public enum CanisterScenario
    {
        Holding = 0,
        Releasing = 1,
        Leaking = 2,
        Empty = 3,
        Burst = 4,
        Straining = 5,
        NearLimit = 6,
    }

    public sealed class CanisterInterfaceViewModel : IMachineInterfaceViewModel
    {
        public const string DefaultDeviceKind = "Gas Canister";

        public string Title { get; set; } = "CANISTER · ATMOSPHERICS";

        public string ModelLabel { get; set; } = "PGC-90 · portable gas canister";

        public string DeviceTitle { get; set; } = "PGC-90";

        public string Subtitle { get; set; } = DefaultDeviceKind;

        public string ConnectionStatus { get; set; } = "PORTABLE · NO PORT";

        public string FooterText { get; set; } = "SS3D Atmospherics — Portable Gas Canister";

        public CanisterScenario Scenario { get; set; }

        public string StatusBadgeText { get; set; } = "SEALED";

        public string StatusHeadline { get; set; } = "Holding Pressure";

        public string StatusSubline { get; set; } = "Valve shut — nothing escaping.";

        public StatusTone StatusTone { get; set; } = StatusTone.Neutral;

        /// <summary>Names the tank reading and what its casing can hold.</summary>
        public string TankLabel { get; set; } = "Tank";

        public string TankPressureText { get; set; } = "4559.6 kPa";

        public StatusTone TankTone { get; set; } = StatusTone.Neutral;

        public string RoomPressureText { get; set; } = "101.3 kPa";

        public string FlowGlyph { get; set; } = "·";

        public StatusTone FlowTone { get; set; } = StatusTone.Neutral;

        public string FlowStatusText { get; set; } = "No flow";

        public StatusTone FlowStatusTone { get; set; } = StatusTone.Neutral;

        public string ContentsText { get; set; } = "—";

        public bool ValveOpen { get; set; }

        /// <summary>A burst canister has no valve left to work.</summary>
        public bool ControlsLocked { get; set; }

        public int ReleasePressureKpa { get; set; } = 101;

        public string ReleaseValueText => $"{ReleasePressureKpa} kPa";
    }
}
