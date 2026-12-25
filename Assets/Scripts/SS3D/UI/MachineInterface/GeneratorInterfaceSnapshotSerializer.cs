using FishNet.Serializing;

namespace SS3D.UI.MachineInterface
{
    public static class GeneratorInterfaceSnapshotSerializer
    {
        public static void WriteGeneratorInterfaceSnapshot(this Writer writer, GeneratorInterfaceSnapshot snapshot)
        {
            writer.WriteInt32(snapshot.MachineObjectId);
            writer.WriteString(snapshot.InterfaceId);
            writer.WriteString(snapshot.Subtitle);
            writer.WriteBoolean(snapshot.Running);
            writer.WriteBoolean(snapshot.Bolted);
            writer.WriteUInt8Unpacked(snapshot.Sheets);
            writer.WriteBoolean(snapshot.HasFuel);
            writer.WriteUInt16(snapshot.SecondsLeft);
            writer.WriteUInt8Unpacked(snapshot.Level);
            writer.WriteSingle(snapshot.LevelKw);
            writer.WriteBoolean(snapshot.LimiterOff);
            writer.WriteUInt16(snapshot.Heat);
        }

        public static GeneratorInterfaceSnapshot ReadGeneratorInterfaceSnapshot(this Reader reader)
        {
            return new GeneratorInterfaceSnapshot
            {
                MachineObjectId = reader.ReadInt32(),
                InterfaceId = reader.ReadStringAllocated(),
                Subtitle = reader.ReadStringAllocated(),
                Running = reader.ReadBoolean(),
                Bolted = reader.ReadBoolean(),
                Sheets = reader.ReadUInt8Unpacked(),
                HasFuel = reader.ReadBoolean(),
                SecondsLeft = reader.ReadUInt16(),
                Level = reader.ReadUInt8Unpacked(),
                LevelKw = reader.ReadSingle(),
                LimiterOff = reader.ReadBoolean(),
                Heat = reader.ReadUInt16(),
            };
        }
    }
}
