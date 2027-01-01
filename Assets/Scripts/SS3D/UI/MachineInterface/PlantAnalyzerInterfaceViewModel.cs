using System.Collections.Generic;

namespace SS3D.UI.MachineInterface
{
    /// <summary>A plant analyzer's screen: how the plant does, its numbers, its genes, what it can turn into, its reagents and its tray.</summary>
    public sealed class PlantAnalyzerInterfaceViewModel : IMachineInterfaceViewModel
    {
        public string Title => "Plant Analyzer";

        public string Subtitle { get; set; } = string.Empty;

        public StatusTone StatusTone { get; set; } = StatusTone.Neutral;

        public string StatusHeadline { get; set; } = string.Empty;

        public string StatusWords { get; set; } = string.Empty;

        public bool HasPlant { get; set; }

        public bool IsTray { get; set; }

        public List<(string Name, string Value)> Numbers { get; } = new();

        public List<string> Genes { get; } = new();

        /// <summary>The crops it can mutate into.</summary>
        public List<string> Mutations { get; } = new();

        public DispenserReagentRow[] Reagents { get; set; } = System.Array.Empty<DispenserReagentRow>();

        public List<(string Name, string Value)> Tray { get; } = new();
    }
}
