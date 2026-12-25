using System.Collections.Generic;

namespace SS3D.UI.MachineInterface
{
    /// <summary>A handheld gas analyzer's screen (/tg/ <c>GasAnalyzer.tsx</c>): one gas mixture, and whether to breathe it.</summary>
    public sealed class GasAnalyzerInterfaceViewModel : IMachineInterfaceViewModel
    {
        public string Title { get; set; } = "Gas Analyzer";

        public string ModelLabel { get; set; } = "GA-1 · gas analyzer";

        public string Subtitle { get; set; } = string.Empty;

        public string StatusBadgeText { get; set; } = "EMPTY";

        public string StatusHeadline { get; set; } = "Empty";

        public string StatusSubline { get; set; } = string.Empty;

        public StatusTone StatusTone { get; set; } = StatusTone.Neutral;

        public bool Live { get; set; }

        public string PressureText { get; set; } = "0.00";

        public string TemperatureText { get; set; } = string.Empty;

        public string AmountText { get; set; } = string.Empty;

        public List<GasMixSegment> Segments { get; set; } = new();

        /// <summary>Only the gases that are there, most first.</summary>
        public List<GasCompositionRowView> Gases { get; set; } = new();
    }
}
