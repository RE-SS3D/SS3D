using System;

namespace SS3D.UI.MachineInterface
{
    public sealed class HandLabelerInterfaceViewModel : IMachineInterfaceViewModel
    {
        public string Title => "Hand labeler";

        public string Text { get; set; } = string.Empty;

        public int LabelsLeft { get; set; }

        public Action<string> SendText { get; set; }
    }
}
