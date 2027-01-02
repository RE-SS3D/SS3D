namespace SS3D.UI.MachineInterface
{
    public sealed class PhotocopierInterfaceViewModel : IMachineInterfaceViewModel
    {
        public string Title => "Photocopier";

        public string Subtitle { get; set; } = "Photocopier";

        public string Original { get; set; } = string.Empty;

        public bool HasOriginal => !string.IsNullOrEmpty(Original);

        public bool HasToner { get; set; }

        public int TonerPercent { get; set; }

        public int Sheets { get; set; }

        public int MaxSheets { get; set; } = 30;

        public int Copies { get; set; } = 1;

        public int JobLeft { get; set; }

        public int JobSize { get; set; }

        public bool IsBusy => JobSize > 0;
    }
}
