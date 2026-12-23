namespace SS3D.UI.MachineInterface
{
    /// <summary>Which way the gravity charge is moving, as the Charge Mode tag's icon shows it.</summary>
    public enum GravityChargeModeIcon
    {
        /// <summary>Full and holding.</summary>
        Full,

        /// <summary>Charging.</summary>
        Up,

        /// <summary>Discharging.</summary>
        Down,

        /// <summary>Empty and not charging.</summary>
        None,
    }

    /// <summary>
    /// The gravity generator's panel (/tg/ <c>GravityGenerator.jsx</c>; the UI bible's "Gravity generator" page): the chip
    /// says whether the station has gravity, the charge section is /tg/'s Gravity Charge and Charge Mode with the time to
    /// full or empty, and the power section the breaker with the room's power under it.
    /// </summary>
    public sealed class GravityGeneratorInterfaceViewModel : IMachineInterfaceViewModel
    {
        public const string DefaultDeviceKind = "Gravity Generator";

        public string Title { get; set; } = "Gravity generator";

        public string ModelLabel { get; set; } = "GG-3 · gravity generator";

        public string Subtitle { get; set; } = DefaultDeviceKind;

        public string StatusBadgeText { get; set; } = "ON";

        public string StatusHeadline { get; set; } = "Gravity on";

        public string StatusSubline { get; set; } = "The station has gravity";

        public StatusTone StatusTone { get; set; } = StatusTone.Success;

        /// <summary>False: /tg/'s "No data available" in place of the readings and the switch.</summary>
        public bool Operational { get; set; } = true;

        /// <summary>The breaker switch.</summary>
        public bool PowerOn { get; set; } = true;

        public bool PowerLocked { get; set; }

        /// <summary>What the breaker does in this state.</summary>
        public string BreakerHint { get; set; } = "Lets it charge and hold";

        /// <summary>0 to 100.</summary>
        public int ChargePercent { get; set; } = 100;

        /// <summary>/tg/'s bar: good from 70%, average from 30%, bad below.</summary>
        public StatusTone ChargeTone { get; set; } = StatusTone.Success;

        /// <summary>/tg/ Charge Mode: Fully charged, Not charging, Charging or Discharging.</summary>
        public string ChargeModeText { get; set; } = "Fully charged";

        public StatusTone ChargeModeTone { get; set; } = StatusTone.Success;

        public GravityChargeModeIcon ChargeModeIcon { get; set; } = GravityChargeModeIcon.Full;

        /// <summary>Under the bar: the time to full or empty, or what keeps it holding.</summary>
        public string ChargeHint { get; set; } = string.Empty;

        /// <summary>Whether the room's APC feeds it.</summary>
        public bool RoomPowered { get; set; } = true;

        public string RoomPowerText { get; set; } = string.Empty;
    }
}
