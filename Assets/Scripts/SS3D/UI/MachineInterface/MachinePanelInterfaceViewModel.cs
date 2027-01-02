using System;
using SS3D.Systems.Furniture.TrashRoom;

namespace SS3D.UI.MachineInterface
{
    public sealed class MachinePanelInterfaceViewModel : IMachineInterfaceViewModel
    {
        public string Title { get; set; } = string.Empty;

        public string Model { get; set; } = string.Empty;

        public string Purpose { get; set; } = string.Empty;

        public string Status { get; set; } = string.Empty;

        public PanelRow[] Rows { get; set; } = Array.Empty<PanelRow>();
    }
}
