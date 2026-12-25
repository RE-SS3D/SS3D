using FishNet.Serializing;
using SS3D.Systems.Atmospherics.Pipes;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// Shares go as floats: the byte steps of <see cref="GasPanelSnapshotSerializer.WriteLine"/> (0.4%) would hide plasma
    /// at the air alarm's limit (0.1%).
    /// </summary>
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
            writer.WriteUInt8Unpacked((byte)snapshot.Hazards);
            writer.WriteSingle(snapshot.Reading.PressureKpa);
            int count = snapshot.Reading.Fractions?.Length ?? 0;
            writer.WriteUInt8Unpacked((byte)count);
            for (int i = 0; i < count; i++)
                writer.WriteSingle(snapshot.Reading.Fractions[i]);
        }

        public static GasAnalyzerInterfaceSnapshot ReadGasAnalyzerInterfaceSnapshot(this Reader reader)
        {
            var snapshot = new GasAnalyzerInterfaceSnapshot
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
                Hazards = (AirAlarmState)reader.ReadUInt8Unpacked(),
                Reading = new GasLineReading { PressureKpa = reader.ReadSingle() },
            };
            snapshot.Reading.Fractions = new float[reader.ReadUInt8Unpacked()];
            for (int i = 0; i < snapshot.Reading.Fractions.Length; i++)
                snapshot.Reading.Fractions[i] = reader.ReadSingle();

            return snapshot;
        }
    }
}
