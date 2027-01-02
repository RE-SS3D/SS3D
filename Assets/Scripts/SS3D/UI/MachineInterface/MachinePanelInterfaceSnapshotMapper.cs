using System;
using SS3D.Systems.Furniture.TrashRoom;

namespace SS3D.UI.MachineInterface
{
    public static class MachinePanelInterfaceSnapshotMapper
    {
        public static MachinePanelInterfaceViewModel ToViewModel(MachinePanelInterfaceSnapshot snapshot) => new()
        {
            Title = snapshot.Title,
            Model = snapshot.Model,
            Purpose = snapshot.Purpose,
            Status = snapshot.Status,
            Rows = snapshot.Rows ?? Array.Empty<PanelRow>(),
        };
    }
}
