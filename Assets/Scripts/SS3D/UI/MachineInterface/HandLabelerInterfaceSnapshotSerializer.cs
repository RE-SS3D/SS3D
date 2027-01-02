using FishNet.Serializing;

namespace SS3D.UI.MachineInterface
{
    public static class HandLabelerInterfaceSnapshotSerializer
    {
        public static void WriteHandLabelerInterfaceSnapshot(this Writer writer, HandLabelerInterfaceSnapshot snapshot)
        {
            writer.WriteString(snapshot.InterfaceId);
            writer.WriteString(snapshot.Text);
            writer.WriteUInt8Unpacked(snapshot.LabelsLeft);
        }

        public static HandLabelerInterfaceSnapshot ReadHandLabelerInterfaceSnapshot(this Reader reader) => new()
        {
            InterfaceId = reader.ReadStringAllocated(),
            Text = reader.ReadStringAllocated(),
            LabelsLeft = reader.ReadUInt8Unpacked(),
        };
    }
}
