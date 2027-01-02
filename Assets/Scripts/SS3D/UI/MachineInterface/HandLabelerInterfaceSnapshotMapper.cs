namespace SS3D.UI.MachineInterface
{
    public static class HandLabelerInterfaceSnapshotMapper
    {
        public static HandLabelerInterfaceViewModel ToViewModel(HandLabelerInterfaceSnapshot snapshot) => new()
        {
            Text = snapshot.Text ?? string.Empty,
            LabelsLeft = snapshot.LabelsLeft,
            SendText = snapshot.SendText,
        };
    }
}
