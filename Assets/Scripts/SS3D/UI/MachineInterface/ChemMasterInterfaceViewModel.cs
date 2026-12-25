using System;
using System.Collections.Generic;
using SS3D.UI.MachineInterface.Bindings;

namespace SS3D.UI.MachineInterface
{
    /// <summary>What the ChemMaster panel draws; <see cref="ChemMasterInterfaceSnapshotMapper"/> decides it.</summary>
    public sealed class ChemMasterInterfaceViewModel : IMachineInterfaceViewModel
    {
        public string Title => "ChemMaster";

        public string Subtitle { get; set; } = string.Empty;

        public StatusTone StatusTone { get; set; } = StatusTone.Success;

        public string StatusHeadline { get; set; } = "Ready";

        public string StatusWords { get; set; } = string.Empty;

        public VesselPanelModel Vessel { get; set; } = new();

        /// <summary>Beside each of <see cref="VesselPanelModel.Contents"/>: its registry index and its switch.</summary>
        public ushort[] Reagents { get; set; } = Array.Empty<ushort>();

        public bool[] Picked { get; set; } = Array.Empty<bool>();

        public bool Bottles { get; set; }

        public IReadOnlyList<int> SizesMl { get; set; } = Array.Empty<int>();

        public int SizeIndex { get; set; }

        /// <summary>"×4", and under it what they are and what stays.</summary>
        public string Sum { get; set; } = string.Empty;

        public string SumWords { get; set; } = string.Empty;

        public string MakeText { get; set; } = "Make";

        public bool CanMake { get; set; }

        /// <summary>A run is on: how many it makes, how many are made.</summary>
        public bool Making { get; set; }

        public int Planned { get; set; }

        public int Made { get; set; }
    }
}
