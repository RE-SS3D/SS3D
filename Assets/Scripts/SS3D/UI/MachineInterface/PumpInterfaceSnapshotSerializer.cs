using FishNet.Serializing;

namespace SS3D.UI.MachineInterface
{
    public static class PumpInterfaceSnapshotSerializer
    {
        public static void WritePumpInterfaceSnapshot(this Writer writer, PumpInterfaceSnapshot snapshot)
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
            writer.WriteUInt8Unpacked(snapshot.Regulation);
            writer.WriteInt32(snapshot.TargetOutletPressureKpa);
            writer.WriteInt32(snapshot.TargetLitresPerSecond);
            writer.WriteSingle(snapshot.InletPressureKpa);
            writer.WriteSingle(snapshot.OutletPressureKpa);
            writer.WriteSingle(snapshot.FlowMolesPerSecond);
        }

        public static PumpInterfaceSnapshot ReadPumpInterfaceSnapshot(this Reader reader)
        {
            return new PumpInterfaceSnapshot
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
                Regulation = reader.ReadUInt8Unpacked(),
                TargetOutletPressureKpa = reader.ReadInt32(),
                TargetLitresPerSecond = reader.ReadInt32(),
                InletPressureKpa = reader.ReadSingle(),
                OutletPressureKpa = reader.ReadSingle(),
                FlowMolesPerSecond = reader.ReadSingle(),
            };
        }
    }
}
