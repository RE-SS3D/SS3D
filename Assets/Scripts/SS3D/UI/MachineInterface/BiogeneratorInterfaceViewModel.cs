using SS3D.UI.MachineInterface.Bindings;

namespace SS3D.UI.MachineInterface
{
    /// <summary>What the biogenerator's panel draws; <see cref="BiogeneratorInterfaceSnapshotMapper"/> decides it.</summary>
    public sealed class BiogeneratorInterfaceViewModel : IMachineInterfaceViewModel
    {
        public string Title => "Biogenerator";

        public string Subtitle { get; set; } = string.Empty;

        public StatusTone StatusTone { get; set; } = StatusTone.Neutral;

        public string StatusHeadline { get; set; } = string.Empty;

        public string StatusWords { get; set; } = string.Empty;

        public DispenserReagentRow[] Products { get; set; } = System.Array.Empty<DispenserReagentRow>();

        /// <summary>Whether a press of each product pours.</summary>
        public bool[] CanPour { get; set; } = System.Array.Empty<bool>();

        public int LitProduct { get; set; } = -1;

        public string Biomass { get; set; } = string.Empty;

        public string HopperWords { get; set; } = string.Empty;

        /// <summary>0 to 1: how full the hopper is.</summary>
        public float HopperFraction { get; set; }

        public int[] StepsMl { get; set; } = System.Array.Empty<int>();

        public int StepIndex { get; set; } = -1;

        public VesselPanelModel Vessel { get; set; } = new();
    }
}
