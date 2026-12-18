using FishNet.Serializing;

namespace SS3D.UI.MachineInterface
{
    public static class DisposalUnitInterfaceSnapshotSerializer
    {
        public static void WriteDisposalUnitInterfaceSnapshot(this Writer writer, DisposalUnitInterfaceSnapshot snapshot)
        {
            writer.WriteInt32(snapshot.MachineObjectId);
            writer.WriteString(snapshot.InterfaceId);
            writer.WriteString(snapshot.Subtitle);
            writer.WriteBoolean(snapshot.Charging);
            writer.WriteBoolean(snapshot.Full);
            writer.WriteBoolean(snapshot.HandleDown);
            writer.WriteBoolean(snapshot.Loaded);
            writer.WriteBoolean(snapshot.Flushing);
            writer.WriteUInt8Unpacked(snapshot.PressurePercent);
            writer.WriteBoolean(snapshot.PanelOpen);
        }

        public static DisposalUnitInterfaceSnapshot ReadDisposalUnitInterfaceSnapshot(this Reader reader)
        {
            return new DisposalUnitInterfaceSnapshot
            {
                MachineObjectId = reader.ReadInt32(),
                InterfaceId = reader.ReadStringAllocated(),
                Subtitle = reader.ReadStringAllocated(),
                Charging = reader.ReadBoolean(),
                Full = reader.ReadBoolean(),
                HandleDown = reader.ReadBoolean(),
                Loaded = reader.ReadBoolean(),
                Flushing = reader.ReadBoolean(),
                PressurePercent = reader.ReadUInt8Unpacked(),
                PanelOpen = reader.ReadBoolean(),
            };
        }
    }
}
