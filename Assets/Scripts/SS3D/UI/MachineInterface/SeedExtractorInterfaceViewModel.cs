using System.Collections.Generic;
using SS3D.UI.MachineInterface.Bindings;

namespace SS3D.UI.MachineInterface
{
    /// <summary>One row of the seed extractor's panel.</summary>
    public readonly struct SeedPileRow
    {
        public readonly int Id;
        public readonly string Name;
        public readonly string Numbers;
        public readonly string Count;

        public SeedPileRow(int id, string name, string numbers, string count)
        {
            Id = id;
            Name = name;
            Numbers = numbers;
            Count = count;
        }
    }

    /// <summary>What the seed extractor's panel draws; <see cref="SeedExtractorInterfaceSnapshotMapper"/> decides it.</summary>
    public sealed class SeedExtractorInterfaceViewModel : IMachineInterfaceViewModel
    {
        public string Title => "Seed extractor";

        public string Subtitle { get; set; } = string.Empty;

        public StatusTone StatusTone { get; set; } = StatusTone.Neutral;

        public string StatusHeadline { get; set; } = string.Empty;

        public string StatusWords { get; set; } = string.Empty;

        public List<SeedPileRow> Rows { get; } = new();
    }
}
