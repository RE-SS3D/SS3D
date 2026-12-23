using FishNet.Serializing;
using SS3D.Systems.Gravity;

namespace SS3D.UI.MachineInterface
{
    public static class GravityGeneratorInterfaceSnapshotSerializer
    {
        public static void WriteGravityGeneratorInterfaceSnapshot(this Writer writer, GravityGeneratorInterfaceSnapshot snapshot)
        {
            writer.WriteInt32(snapshot.MachineObjectId);
            writer.WriteString(snapshot.InterfaceId);
            writer.WriteString(snapshot.Subtitle);
            writer.WriteBoolean(snapshot.Operational);
            writer.WriteBoolean(snapshot.Breaker);
            writer.WriteBoolean(snapshot.On);
            writer.WriteUInt8Unpacked((byte)snapshot.Charging);
            writer.WriteUInt8Unpacked(snapshot.ChargePercent);
            writer.WriteBoolean(snapshot.Powered);
        }

        public static GravityGeneratorInterfaceSnapshot ReadGravityGeneratorInterfaceSnapshot(this Reader reader)
        {
            return new GravityGeneratorInterfaceSnapshot
            {
                MachineObjectId = reader.ReadInt32(),
                InterfaceId = reader.ReadStringAllocated(),
                Subtitle = reader.ReadStringAllocated(),
                Operational = reader.ReadBoolean(),
                Breaker = reader.ReadBoolean(),
                On = reader.ReadBoolean(),
                Charging = (GravityChargeState)reader.ReadUInt8Unpacked(),
                ChargePercent = reader.ReadUInt8Unpacked(),
                Powered = reader.ReadBoolean(),
            };
        }
    }
}
