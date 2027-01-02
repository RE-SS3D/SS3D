using FishNet.Serializing;

namespace SS3D.UI.MachineInterface
{
    public static class PhotocopierInterfaceSnapshotSerializer
    {
        public static void WritePhotocopierInterfaceSnapshot(this Writer writer, PhotocopierInterfaceSnapshot snapshot)
        {
            writer.WriteString(snapshot.InterfaceId);
            writer.WriteString(snapshot.Subtitle);
            writer.WriteString(snapshot.Original);
            writer.WriteBoolean(snapshot.HasToner);
            writer.WriteUInt8Unpacked(snapshot.TonerPercent);
            writer.WriteUInt16(snapshot.Sheets);
            writer.WriteUInt16(snapshot.MaxSheets);
            writer.WriteUInt8Unpacked(snapshot.Copies);
            writer.WriteUInt8Unpacked(snapshot.JobLeft);
            writer.WriteUInt8Unpacked(snapshot.JobSize);
        }

        public static PhotocopierInterfaceSnapshot ReadPhotocopierInterfaceSnapshot(this Reader reader) => new()
        {
            InterfaceId = reader.ReadStringAllocated(),
            Subtitle = reader.ReadStringAllocated(),
            Original = reader.ReadStringAllocated(),
            HasToner = reader.ReadBoolean(),
            TonerPercent = reader.ReadUInt8Unpacked(),
            Sheets = reader.ReadUInt16(),
            MaxSheets = reader.ReadUInt16(),
            Copies = reader.ReadUInt8Unpacked(),
            JobLeft = reader.ReadUInt8Unpacked(),
            JobSize = reader.ReadUInt8Unpacked(),
        };
    }
}
