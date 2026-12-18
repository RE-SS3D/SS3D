namespace SS3D.UI.MachineInterface
{
    public static class DisposalUnitInterfaceSnapshotMapper
    {
        public static DisposalUnitInterfaceViewModel ToViewModel(DisposalUnitInterfaceSnapshot snapshot)
        {
            var model = new DisposalUnitInterfaceViewModel
            {
                Subtitle = snapshot.Subtitle,
                PressurePercent = snapshot.PressurePercent,
                HandleDown = snapshot.HandleDown,
                PumpOn = snapshot.Charging,
                PumpLocked = snapshot.Full || snapshot.Flushing,
                HandleLocked = snapshot.Flushing || (snapshot.PanelOpen && !snapshot.HandleDown),
                Loaded = snapshot.Loaded,
                ContentsText = snapshot.Loaded ? "Something inside" : "Nothing inside",
            };

            if (snapshot.Flushing)
            {
                Set(model, "FLUSHING", "Flushing", "The contents are on their way.", StatusTone.Warning);
            }
            else if (snapshot.Full)
            {
                Set(model, "READY", "Ready to Flush", snapshot.HandleDown ? "Handle pulled: flushing in a few seconds." : "Pull the handle to flush.",
                    StatusTone.Success);
            }
            else if (snapshot.Charging)
            {
                Set(model, "PRESSURIZING", "Pressurizing",
                    snapshot.HandleDown ? "Flushes as soon as the pressure is up." : "Pumping in air from the room.",
                    StatusTone.Warning);
            }
            else
            {
                Set(model, "OFF", "Pump Off", "No pressure builds until the pump is on.", StatusTone.Neutral);
            }

            model.PressureTone = model.StatusTone;
            return model;
        }

        private static void Set(DisposalUnitInterfaceViewModel model, string badge, string headline, string subline, StatusTone tone)
        {
            model.StatusBadgeText = badge;
            model.StatusHeadline = headline;
            model.StatusSubline = subline;
            model.StatusTone = tone;
        }
    }
}
