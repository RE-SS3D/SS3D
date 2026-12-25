using System;
using SS3D.UI.MachineInterface.Bindings;

namespace SS3D.UI.MachineInterface
{
    /// <summary>What the dispenser panel draws; <see cref="ReagentDispenserInterfaceSnapshotMapper"/> decides it.</summary>
    public sealed class ReagentDispenserInterfaceViewModel : IMachineInterfaceViewModel
    {
        public const string ChemDeviceKind = "Chem Dispenser";

        public const string DrinksDeviceKind = "Drinks Dispenser";

        public string Title { get; set; } = "Chem dispenser";

        public string ModelLabel { get; set; } = "CD-2 · chemical dispenser";

        public string Subtitle { get; set; } = ChemDeviceKind;

        /// <summary>The bar's dispenser: trade colour, a soda can, no recipes.</summary>
        public bool Drinks { get; set; }

        public StatusTone StatusTone { get; set; } = StatusTone.Success;

        public string StatusHeadline { get; set; } = "Ready";

        public string StatusWords { get; set; } = string.Empty;

        public DispenserReagentRow[] Taps { get; set; } = Array.Empty<DispenserReagentRow>();

        /// <summary>The tap lit as just pressed, or -1.</summary>
        public int LitTap { get; set; } = -1;

        public bool TapsEnabled { get; set; }

        public string TapsHint { get; set; } = string.Empty;

        public int[] StepsMl { get; set; } = Array.Empty<int>();

        /// <summary>The picked amount, or -1 when there is no vessel to pick for.</summary>
        public int StepIndex { get; set; } = -1;

        public bool AmountsEnabled { get; set; }

        public string AmountsHint { get; set; } = string.Empty;

        /// <summary>0 to 1: how full the store is.</summary>
        public float ChargeFraction { get; set; } = 1f;

        public string ChargeWords { get; set; } = string.Empty;

        /// <summary>The store can't pay for the next press.</summary>
        public bool ChargeLow { get; set; }

        /// <summary>A line under the charge about how it pours, the drinks one's chill; empty for none.</summary>
        public string PourWords { get; set; } = string.Empty;

        public VesselPanelModel Vessel { get; set; } = new();

        /// <summary>The recipe book: the medicines, then what they are made from. Empty for the bar's.</summary>
        public DispenserRecipeRow[] Medicines { get; set; } = Array.Empty<DispenserRecipeRow>();

        public DispenserRecipeRow[] Steps { get; set; } = Array.Empty<DispenserRecipeRow>();
    }
}
