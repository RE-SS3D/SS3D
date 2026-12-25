namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// A fuel generator's panel (/tg/ <c>PortableGenerator.jsx</c>): its fuel and how long that lasts, the switch and the
    /// power level, and its heat.
    /// </summary>
    public sealed class GeneratorInterfaceViewModel : IMachineInterfaceViewModel
    {
        public const string DefaultDeviceKind = "Portable Generator";

        public string Title { get; set; } = "P.A.C.M.A.N. generator";

        public string ModelLabel { get; set; } = "PACMAN · portable generator";

        public string Subtitle { get; set; } = DefaultDeviceKind;

        public string StatusBadgeText { get; set; } = "OFF";

        public string StatusHeadline { get; set; } = "Off";

        public string StatusSubline { get; set; } = string.Empty;

        public StatusTone StatusTone { get; set; } = StatusTone.Warning;

        public int Sheets { get; set; }

        /// <summary>0 to 100: of a full bay.</summary>
        public int FuelPercent { get; set; }

        public StatusTone FuelTone { get; set; } = StatusTone.Success;

        public string TimeLeftText { get; set; } = string.Empty;

        public string FuelHint { get; set; } = string.Empty;

        public bool CanEject { get; set; }

        public bool Running { get; set; }

        public bool SwitchLocked { get; set; }

        public string OutputText { get; set; } = string.Empty;

        public int Level { get; set; } = 1;

        public bool LimiterOff { get; set; }

        /// <summary>0 to 100: of the heat it blows up at.</summary>
        public int HeatPercent { get; set; }

        public StatusTone HeatTone { get; set; } = StatusTone.Success;

        public string HeatText { get; set; } = "Cold";

        public string HeatHint { get; set; } = string.Empty;
    }
}
