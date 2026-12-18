using FishNet.Serializing;

namespace SS3D.UI.MachineInterface
{
    public static class DestinationTaggerInterfaceSnapshotSerializer
    {
        public static void WriteDestinationTaggerInterfaceSnapshot(this Writer writer, DestinationTaggerInterfaceSnapshot snapshot)
        {
            writer.WriteInt32(snapshot.MachineObjectId);
            writer.WriteString(snapshot.InterfaceId);
            writer.WriteUInt8Unpacked(snapshot.Destination);
        }

        public static DestinationTaggerInterfaceSnapshot ReadDestinationTaggerInterfaceSnapshot(this Reader reader)
        {
            return new DestinationTaggerInterfaceSnapshot
            {
                MachineObjectId = reader.ReadInt32(),
                InterfaceId = reader.ReadStringAllocated(),
                Destination = reader.ReadUInt8Unpacked(),
            };
        }
    }
}
