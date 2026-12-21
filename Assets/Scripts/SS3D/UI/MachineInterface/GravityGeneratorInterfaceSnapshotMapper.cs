using SS3D.Systems.Gravity;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// The gravity generator panel's words and colours (the UI bible's "Gravity generator" page, after /tg/
    /// <c>GravityGenerator.jsx</c>): the chip says whether the station has gravity and what comes next; the charge
    /// section keeps /tg/'s Charge Mode and bar colours and adds the time to full or empty; the power section says what
    /// the breaker does and whether the room has power.
    /// </summary>
    public static class GravityGeneratorInterfaceSnapshotMapper
    {
        /// <summary>/tg/ <c>charging_state</c> values.</summary>
        public const byte Idle = 0;
        public const byte Charging = 1;
        public const byte Discharging = 2;

        /// <summary>Seconds the charge takes to move 1 %: one /tg/ step moves it by its charge step.</summary>
        private const float SecondsPerPercent = GravityGeneratorRules.ProcessSeconds / GravityGeneratorRules.ChargeStep;

        public static GravityGeneratorInterfaceViewModel ToViewModel(GravityGeneratorInterfaceSnapshot snapshot)
        {
            int percent = snapshot.ChargePercent;
            var model = new GravityGeneratorInterfaceViewModel
            {
                Subtitle = snapshot.Subtitle,
                Operational = snapshot.Operational,
                PowerOn = snapshot.Breaker,
                PowerLocked = !snapshot.Operational,
                ChargePercent = percent,
                ChargeTone = ChargeTone(percent),
                RoomPowered = snapshot.Powered,
            };

            if (!snapshot.Operational)
            {
                Chip(model, "FAULT", "Fault", "Needs repair", StatusTone.Danger);
                Mode(model, "No data available", StatusTone.Danger, GravityChargeModeIcon.None);
                return model;
            }

            ShowChip(model, snapshot);
            switch (snapshot.ChargingState)
            {
                case Charging:
                    Mode(model, "Charging", StatusTone.Warning, GravityChargeModeIcon.Up);
                    model.ChargeHint = $"Full in {Seconds(100 - percent)} s";
                    break;
                case Discharging:
                    Mode(model, "Discharging", StatusTone.Warning, GravityChargeModeIcon.Down);
                    model.ChargeHint = $"Empty in {Seconds(percent)} s" + (!snapshot.Breaker
                        ? " · turn the breaker on to charge it back"
                        : !snapshot.Powered ? " · it charges back once the APC has power" : string.Empty);
                    break;
                default:
                    if (snapshot.On)
                    {
                        Mode(model, "Fully charged", StatusTone.Success, GravityChargeModeIcon.Full);
                        model.ChargeHint = "Holds while it has power and the breaker is on";
                    }
                    else
                    {
                        Mode(model, "Not charging", StatusTone.Danger, GravityChargeModeIcon.None);
                        model.ChargeHint = $"{Seconds(100)} s to full once it charges";
                    }

                    break;
            }

            model.BreakerHint = snapshot.Breaker ? "Lets it charge and hold" : percent > 0 ? "Cut: it runs down" : "Turn it on to charge";
            model.RoomPowerText = !snapshot.Powered ? "No power from the room’s APC"
                : snapshot.On ? $"Room power · draws {GravityGeneratorRules.ActiveDrawKw:0} kW"
                : snapshot.ChargingState == Charging ? "Room power · draws nothing until full"
                : "Room power";
            return model;
        }

        /// <summary>/tg/ ProgressBar ranges: good at 0.7 and up, average from 0.3, bad below.</summary>
        public static StatusTone ChargeTone(int percent) =>
            percent >= 70 ? StatusTone.Success : percent >= 30 ? StatusTone.Warning : StatusTone.Danger;

        /// <summary>The chip: whether the station has gravity from this generator, and what comes next.</summary>
        private static void ShowChip(GravityGeneratorInterfaceViewModel model, GravityGeneratorInterfaceSnapshot snapshot)
        {
            if (snapshot.On)
            {
                if (snapshot.ChargingState == Discharging)
                    Chip(model, "ON", "Gravity on", "Fails when the charge runs out", StatusTone.Warning);
                else if (snapshot.ChargingState == Charging)
                    Chip(model, "ON", "Gravity on", "Charging back up", StatusTone.Success);
                else
                    Chip(model, "ON", "Gravity on", "The station has gravity", StatusTone.Success);
                return;
            }

            if (snapshot.ChargingState == Charging)
                Chip(model, "OFF", "Gravity off", "Comes on at full charge", StatusTone.Warning);
            else if (!snapshot.Breaker)
                Chip(model, "OFF", "Gravity off", "Turn the breaker on", StatusTone.Danger);
            else if (!snapshot.Powered)
                Chip(model, "OFF", "Gravity off", "The room has no power", StatusTone.Danger);
            else
                Chip(model, "OFF", "Gravity off", "No gravity on the station", StatusTone.Danger);
        }

        private static int Seconds(int percent) => (int)(percent * SecondsPerPercent + 0.5f);

        private static void Chip(GravityGeneratorInterfaceViewModel model, string badge, string headline, string subline, StatusTone tone)
        {
            model.StatusBadgeText = badge;
            model.StatusHeadline = headline;
            model.StatusSubline = subline;
            model.StatusTone = tone;
        }

        private static void Mode(GravityGeneratorInterfaceViewModel model, string text, StatusTone tone, GravityChargeModeIcon icon)
        {
            model.ChargeModeText = text;
            model.ChargeModeTone = tone;
            model.ChargeModeIcon = icon;
        }
    }
}
