namespace SS3D.UI.MachineInterface
{
    /// <summary>The communications console's one page: where the evacuation stands, and what can be asked for now.</summary>
    public sealed class CommsConsoleViewModel : IMachineInterfaceViewModel
    {
        public string Title => "Communications";

        public string ModelLabel { get; set; } = string.Empty;

        public string LocationLabel { get; set; } = string.Empty;

        public bool Powered { get; set; }

        public string Headline { get; set; } = string.Empty;

        /// <summary>The countdown, or a word where nothing counts down.</summary>
        public string Badge { get; set; } = string.Empty;

        public string Explanation { get; set; } = string.Empty;

        public StatusTone Tone { get; set; }

        public bool CanCall { get; set; }

        public bool CanRecall { get; set; }

        /// <summary>Why neither can be asked for now; empty while one can.</summary>
        public string WhyNot { get; set; } = string.Empty;

        public int RefusalSequence { get; set; }

        public string RefusalText { get; set; } = string.Empty;
    }
}
