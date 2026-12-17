using FishNet.Serializing;

namespace SS3D.UI.MachineInterface
{
    public static class CanisterInterfaceSnapshotSerializer
    {
        public static void WriteCanisterInterfaceSnapshot(this Writer writer, CanisterInterfaceSnapshot snapshot)
        {
            writer.WriteInt32(snapshot.MachineObjectId);
            writer.WriteString(snapshot.InterfaceId);
            writer.WriteString(snapshot.ModelLabel);
            writer.WriteString(snapshot.DeviceTitle);
            writer.WriteString(snapshot.Subtitle);
            writer.WriteUInt8Unpacked(snapshot.Scenario);
            writer.WriteBoolean(snapshot.ValveOpen);
            writer.WriteSingle(snapshot.ReleasePressureKpa);
            writer.WriteSingle(snapshot.TankPressureKpa);
            writer.WriteSingle(snapshot.LimitKpa);
            writer.WriteSingle(snapshot.RoomPressureKpa);
            writer.WriteSingle(snapshot.ReleaseFlow);
            writer.WriteSingle(snapshot.LeakFlow);
            writer.WriteUInt8Unpacked(snapshot.Holes);
            writer.WriteString(snapshot.Contents);
        }

        public static CanisterInterfaceSnapshot ReadCanisterInterfaceSnapshot(this Reader reader)
        {
            return new CanisterInterfaceSnapshot
            {
                MachineObjectId = reader.ReadInt32(),
                InterfaceId = reader.ReadStringAllocated(),
                ModelLabel = reader.ReadStringAllocated(),
                DeviceTitle = reader.ReadStringAllocated(),
                Subtitle = reader.ReadStringAllocated(),
                Scenario = reader.ReadUInt8Unpacked(),
                ValveOpen = reader.ReadBoolean(),
                ReleasePressureKpa = reader.ReadSingle(),
                TankPressureKpa = reader.ReadSingle(),
                LimitKpa = reader.ReadSingle(),
                RoomPressureKpa = reader.ReadSingle(),
                ReleaseFlow = reader.ReadSingle(),
                LeakFlow = reader.ReadSingle(),
                Holes = reader.ReadUInt8Unpacked(),
                Contents = reader.ReadStringAllocated(),
            };
        }
    }
}
