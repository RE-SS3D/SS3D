using FishNet.Serializing;

namespace SS3D.UI.MachineInterface
{
    public static class MeterInterfaceSnapshotSerializer
    {
        public static void WriteMeterInterfaceSnapshot(this Writer writer, MeterInterfaceSnapshot snapshot)
        {
            writer.WriteInt32(snapshot.MachineObjectId);
            writer.WriteString(snapshot.InterfaceId);
            writer.WriteString(snapshot.ModelLabel);
            writer.WriteString(snapshot.DeviceTitle);
            writer.WriteString(snapshot.Subtitle);
            writer.WriteString(snapshot.LineLabel);
            writer.WriteBoolean(snapshot.Connected);
            writer.WriteUInt8Unpacked(snapshot.LinesOnTile);
            writer.WriteSingle(snapshot.TemperatureKelvin);
            writer.WriteSingle(snapshot.Moles);
            writer.WriteSingle(snapshot.VolumeLitres);
            GasPanelSnapshotSerializer.WriteGasRows(writer, snapshot.Gases);
            GasPanelSnapshotSerializer.WriteLine(writer, snapshot.Line);

            int historyCount = snapshot.History?.Length ?? 0;
            writer.WriteUInt8Unpacked((byte)historyCount);
            for (int i = 0; i < historyCount; i++)
            {
                writer.WriteSingle(snapshot.History[i]);
            }
        }

        public static MeterInterfaceSnapshot ReadMeterInterfaceSnapshot(this Reader reader)
        {
            var snapshot = new MeterInterfaceSnapshot
            {
                MachineObjectId = reader.ReadInt32(),
                InterfaceId = reader.ReadStringAllocated(),
                ModelLabel = reader.ReadStringAllocated(),
                DeviceTitle = reader.ReadStringAllocated(),
                Subtitle = reader.ReadStringAllocated(),
                LineLabel = reader.ReadStringAllocated(),
                Connected = reader.ReadBoolean(),
                LinesOnTile = reader.ReadUInt8Unpacked(),
                TemperatureKelvin = reader.ReadSingle(),
                Moles = reader.ReadSingle(),
                VolumeLitres = reader.ReadSingle(),
                Gases = GasPanelSnapshotSerializer.ReadGasRows(reader),
                Line = GasPanelSnapshotSerializer.ReadLine(reader),
            };

            snapshot.History = new float[reader.ReadUInt8Unpacked()];
            for (int i = 0; i < snapshot.History.Length; i++)
            {
                snapshot.History[i] = reader.ReadSingle();
            }

            return snapshot;
        }
    }
}
