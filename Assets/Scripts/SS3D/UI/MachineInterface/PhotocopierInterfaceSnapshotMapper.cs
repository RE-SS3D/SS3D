namespace SS3D.UI.MachineInterface
{
    public static class PhotocopierInterfaceSnapshotMapper
    {
        public static PhotocopierInterfaceViewModel ToViewModel(PhotocopierInterfaceSnapshot snapshot) => new()
        {
            Subtitle = snapshot.Subtitle ?? string.Empty,
            Original = snapshot.Original ?? string.Empty,
            HasToner = snapshot.HasToner,
            TonerPercent = snapshot.TonerPercent,
            Sheets = snapshot.Sheets,
            MaxSheets = snapshot.MaxSheets,
            Copies = snapshot.Copies,
            JobLeft = snapshot.JobLeft,
            JobSize = snapshot.JobSize,
        };
    }
}
