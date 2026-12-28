using FishNet.Serializing;

namespace SS3D.UI.MachineInterface
{
    public static class VentInterfaceSnapshotSerializer
    {
        public static void WriteVentInterfaceSnapshot(this Writer writer, VentInterfaceSnapshot snapshot)
        {
            writer.WriteInt32(snapshot.MachineObjectId);
            writer.WriteString(snapshot.InterfaceId);
            writer.WriteString(snapshot.Title);
            writer.WriteString(snapshot.ModelLabel);
            writer.WriteString(snapshot.DeviceTitle);
            writer.WriteString(snapshot.Subtitle);
            writer.WriteBoolean(snapshot.PowerOk);
            writer.WriteBoolean(snapshot.Powered);
            writer.WriteBoolean(snapshot.Connected);
            writer.WriteUInt8Unpacked(snapshot.Scenario);
            writer.WriteBoolean(snapshot.AccessGranted);
            writer.WriteBoolean(snapshot.AccessScanning);
            writer.WriteBoolean(snapshot.AccessDenied);
            writer.WriteInt32(snapshot.TargetPressureKpa);
            writer.WriteSingle(snapshot.RoomPressureKpa);
            writer.WriteSingle(snapshot.LinePressureKpa);
            writer.WriteBoolean(snapshot.ChecksRoom);
            writer.WriteBoolean(snapshot.ChecksLine);
            writer.WriteInt32(snapshot.LineMinimumKpa);
            writer.WriteBoolean(snapshot.Overclocked);
            writer.WriteInt32(snapshot.FanWearPercent);
            writer.WriteBoolean(snapshot.FanBroken);
        }

        public static VentInterfaceSnapshot ReadVentInterfaceSnapshot(this Reader reader)
        {
            return new VentInterfaceSnapshot
            {
                MachineObjectId = reader.ReadInt32(),
                InterfaceId = reader.ReadStringAllocated(),
                Title = reader.ReadStringAllocated(),
                ModelLabel = reader.ReadStringAllocated(),
                DeviceTitle = reader.ReadStringAllocated(),
                Subtitle = reader.ReadStringAllocated(),
                PowerOk = reader.ReadBoolean(),
                Powered = reader.ReadBoolean(),
                Connected = reader.ReadBoolean(),
                Scenario = reader.ReadUInt8Unpacked(),
                AccessGranted = reader.ReadBoolean(),
                AccessScanning = reader.ReadBoolean(),
                AccessDenied = reader.ReadBoolean(),
                TargetPressureKpa = reader.ReadInt32(),
                RoomPressureKpa = reader.ReadSingle(),
                LinePressureKpa = reader.ReadSingle(),
                ChecksRoom = reader.ReadBoolean(),
                ChecksLine = reader.ReadBoolean(),
                LineMinimumKpa = reader.ReadInt32(),
                Overclocked = reader.ReadBoolean(),
                FanWearPercent = reader.ReadInt32(),
                FanBroken = reader.ReadBoolean(),
            };
        }
    }
}
