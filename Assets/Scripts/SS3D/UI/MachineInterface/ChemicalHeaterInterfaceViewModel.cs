using SS3D.UI.MachineInterface.Bindings;

namespace SS3D.UI.MachineInterface
{
    /// <summary>What the heater panel draws; <see cref="ChemicalHeaterInterfaceSnapshotMapper"/> decides it.</summary>
    public sealed class ChemicalHeaterInterfaceViewModel : IMachineInterfaceViewModel
    {
        public string Title => "Heater";

        public string Subtitle { get; set; } = string.Empty;

        public StatusTone StatusTone { get; set; } = StatusTone.Neutral;

        public string StatusHeadline { get; set; } = "Off";

        public string StatusWords { get; set; } = string.Empty;

        public bool On { get; set; }

        /// <summary>The vessel's temperature, or the word for having none.</summary>
        public string Now { get; set; } = string.Empty;

        public string NowWords { get; set; } = string.Empty;

        /// <summary>0 to 1 along the scale: the vessel's temperature and the target.</summary>
        public float NowFraction { get; set; }

        public float TargetFraction { get; set; }

        public bool Cold { get; set; }

        public string Target { get; set; } = string.Empty;

        public string SwitchHint { get; set; } = string.Empty;

        public string WaitsFor { get; set; } = string.Empty;

        public string WaitsFrom { get; set; } = string.Empty;

        /// <summary>"Catches at 57 °C", when the target is past it; empty otherwise.</summary>
        public string FireWords { get; set; } = string.Empty;

        public VesselPanelModel Vessel { get; set; } = new();
    }
}
