using FishNet.Serializing;

namespace SS3D.UI.MachineInterface
{
    /// <summary>FishNet serializer for <see cref="CommsConsoleSnapshot"/>.</summary>
    public static class CommsConsoleSnapshotSerializer
    {
        public static void WriteCommsConsoleSnapshot(this Writer writer, CommsConsoleSnapshot snapshot)
        {
            writer.WriteInt32(snapshot.MachineObjectId);
            writer.WriteString(snapshot.InterfaceId);
            writer.WriteString(snapshot.ModelLabel);
            writer.WriteString(snapshot.LocationLabel);
            writer.WriteBoolean(snapshot.Powered);
            writer.WriteUInt8Unpacked(snapshot.Phase);
            writer.WriteInt32(snapshot.SecondsLeft);
            writer.WriteBoolean(snapshot.RecallLocked);
            writer.WriteString(snapshot.DockName);
            writer.WriteUInt8Unpacked(snapshot.CallRefusal);
            writer.WriteUInt8Unpacked(snapshot.RecallRefusal);
            writer.WriteInt32(snapshot.RefusalSequence);
            writer.WriteString(snapshot.RefusalText);
        }

        public static CommsConsoleSnapshot ReadCommsConsoleSnapshot(this Reader reader)
        {
            return new CommsConsoleSnapshot
            {
                MachineObjectId = reader.ReadInt32(),
                InterfaceId = reader.ReadStringAllocated(),
                ModelLabel = reader.ReadStringAllocated(),
                LocationLabel = reader.ReadStringAllocated(),
                Powered = reader.ReadBoolean(),
                Phase = reader.ReadUInt8Unpacked(),
                SecondsLeft = reader.ReadInt32(),
                RecallLocked = reader.ReadBoolean(),
                DockName = reader.ReadStringAllocated(),
                CallRefusal = reader.ReadUInt8Unpacked(),
                RecallRefusal = reader.ReadUInt8Unpacked(),
                RefusalSequence = reader.ReadInt32(),
                RefusalText = reader.ReadStringAllocated(),
            };
        }
    }
}
