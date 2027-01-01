using FishNet.Serializing;

namespace SS3D.UI.MachineInterface
{
    public static class ApcInterfaceSnapshotSerializer
    {
        public static void WriteApcInterfaceSnapshot(this Writer writer, ApcInterfaceSnapshot snapshot)
        {
            writer.WriteInt32(snapshot.MachineObjectId);
            writer.WriteString(snapshot.InterfaceId);
            writer.WriteString(snapshot.Title);
            writer.WriteString(snapshot.AreaName);
            writer.WriteUInt8Unpacked((byte)snapshot.Breakers.Enabled);
            writer.WriteUInt8Unpacked((byte)snapshot.Breakers.Forced);
            writer.WriteUInt8Unpacked((byte)snapshot.Powered);
            writer.WriteUInt8Unpacked((byte)snapshot.Shed);
            writer.WriteBoolean(snapshot.Shorted);
            writer.WriteBoolean(snapshot.MainBreakerOn);
            writer.WriteBoolean(snapshot.ChargeModeOn);
            writer.WriteUInt8Unpacked(snapshot.PowerState);
            writer.WriteSingle(snapshot.GridInputKw);
            writer.WriteSingle(snapshot.GridAvailableKw);
            writer.WriteSingle(snapshot.LoadOutputKw);
            writer.WriteSingle(snapshot.BatteryCharge);
            writer.WriteUInt8Unpacked(snapshot.BatteryState);
            writer.WriteSingle(snapshot.LightingLoadKw);
            writer.WriteSingle(snapshot.EquipmentLoadKw);
            writer.WriteSingle(snapshot.EnvironmentLoadKw);
            writer.WriteBoolean(snapshot.MultipleApcsInArea);
            writer.WriteBoolean(snapshot.AccessGranted);
            writer.WriteBoolean(snapshot.AccessScanning);
            writer.WriteBoolean(snapshot.AccessDenied);
        }

        public static ApcInterfaceSnapshot ReadApcInterfaceSnapshot(this Reader reader)
        {
            ApcInterfaceSnapshot snapshot = new()
            {
                MachineObjectId = reader.ReadInt32(),
                InterfaceId = reader.ReadStringAllocated(),
                Title = reader.ReadStringAllocated(),
                AreaName = reader.ReadStringAllocated(),
                Breakers = new SS3D.Systems.Electricity.ApcBreakers
                {
                    Enabled = (SS3D.Systems.Electricity.ApcControlFlags)reader.ReadUInt8Unpacked(),
                    Forced = (SS3D.Systems.Electricity.ApcControlFlags)reader.ReadUInt8Unpacked(),
                },
                Powered = (SS3D.Systems.Electricity.ApcControlFlags)reader.ReadUInt8Unpacked(),
                Shed = (SS3D.Systems.Electricity.ApcControlFlags)reader.ReadUInt8Unpacked(),
                Shorted = reader.ReadBoolean(),
                MainBreakerOn = reader.ReadBoolean(),
                ChargeModeOn = reader.ReadBoolean(),
                PowerState = reader.ReadUInt8Unpacked(),
                GridInputKw = reader.ReadSingle(),
                GridAvailableKw = reader.ReadSingle(),
                LoadOutputKw = reader.ReadSingle(),
                BatteryCharge = reader.ReadSingle(),
                BatteryState = reader.ReadUInt8Unpacked(),
                LightingLoadKw = reader.ReadSingle(),
                EquipmentLoadKw = reader.ReadSingle(),
                EnvironmentLoadKw = reader.ReadSingle(),
                MultipleApcsInArea = reader.ReadBoolean(),
                AccessGranted = reader.ReadBoolean(),
                AccessScanning = reader.ReadBoolean(),
                AccessDenied = reader.ReadBoolean(),
            };

            return snapshot;
        }
    }
}
