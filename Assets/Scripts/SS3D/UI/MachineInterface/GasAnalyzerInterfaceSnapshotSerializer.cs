using FishNet.Serializing;

namespace SS3D.UI.MachineInterface
{
    public static class GasAnalyzerInterfaceSnapshotSerializer
    {
        public static void WriteGasAnalyzerInterfaceSnapshot(this Writer writer, GasAnalyzerInterfaceSnapshot snapshot)
        {
            writer.WriteInt32(snapshot.MachineObjectId);
            writer.WriteString(snapshot.InterfaceId);
            writer.WriteUInt8Unpacked((byte)snapshot.Kind);
            writer.WriteString(snapshot.Subject);
            writer.WriteBoolean(snapshot.Live);
            writer.WriteSingle(snapshot.TemperatureKelvin);
            writer.WriteSingle(snapshot.Moles);
            writer.WriteSingle(snapshot.VolumeLitres);
            GasPanelSnapshotSerializer.WriteGasRows(writer, snapshot.Gases);
            GasPanelSnapshotSerializer.WriteLine(writer, snapshot.Reading);
        }

        public static GasAnalyzerInterfaceSnapshot ReadGasAnalyzerInterfaceSnapshot(this Reader reader)
        {
            return new GasAnalyzerInterfaceSnapshot
            {
                MachineObjectId = reader.ReadInt32(),
                InterfaceId = reader.ReadStringAllocated(),
                Kind = (GasAnalyzerSubjectKind)reader.ReadUInt8Unpacked(),
                Subject = reader.ReadStringAllocated(),
                Live = reader.ReadBoolean(),
                TemperatureKelvin = reader.ReadSingle(),
                Moles = reader.ReadSingle(),
                VolumeLitres = reader.ReadSingle(),
                Gases = GasPanelSnapshotSerializer.ReadGasRows(reader),
                Reading = GasPanelSnapshotSerializer.ReadLine(reader),
            };
        }
    }
}
