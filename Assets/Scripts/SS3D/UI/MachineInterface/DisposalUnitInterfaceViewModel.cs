namespace SS3D.UI.MachineInterface
{
    public sealed class DisposalUnitInterfaceViewModel : IMachineInterfaceViewModel
    {
        public const string DefaultDeviceKind = "Disposal Unit";

        public string Title { get; set; } = "DISPOSAL UNIT";

        public string ModelLabel { get; set; } = "DU-1 · pneumatic disposal unit";

        public string Subtitle { get; set; } = DefaultDeviceKind;

        public string StatusBadgeText { get; set; } = "READY";

        public string StatusHeadline { get; set; } = "Ready to Flush";

        public string StatusSubline { get; set; } = string.Empty;

        public StatusTone StatusTone { get; set; } = StatusTone.Success;

        /// <summary>0 to 100: how far towards the pressure a flush needs.</summary>
        public int PressurePercent { get; set; } = 100;

        public StatusTone PressureTone { get; set; } = StatusTone.Success;

        public bool HandleDown { get; set; }

        public bool PumpOn { get; set; }

        /// <summary>A full unit's pump has nothing to do, and the handle can't move mid-flush.</summary>
        public bool PumpLocked { get; set; }

        public bool HandleLocked { get; set; }

        public bool Loaded { get; set; }

        public string ContentsText { get; set; } = "Nothing inside";
    }
}
