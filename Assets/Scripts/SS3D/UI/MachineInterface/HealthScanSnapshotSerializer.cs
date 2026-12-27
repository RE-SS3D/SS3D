using FishNet.Serializing;
using SS3D.Systems.Health;

namespace SS3D.UI.MachineInterface
{
    public static class HealthScanSnapshotSerializer
    {
        public static void WriteHealthScanSnapshot(this Writer writer, HealthScanSnapshot snapshot)
        {
            writer.WriteInt32(snapshot.MachineObjectId);
            writer.WriteString(snapshot.InterfaceId);
            writer.WriteString(snapshot.ModelLabel);
            writer.WriteString(snapshot.DeviceTitle);
            writer.WriteString(snapshot.SubjectName);
            writer.WriteBoolean(snapshot.Live);
            writer.WriteUInt8Unpacked((byte)snapshot.State);
            writer.WriteBoolean(snapshot.IsConscious);
            writer.WriteBoolean(snapshot.IsCardiacArrest);
            writer.WriteUInt8Unpacked((byte)snapshot.CriticalFlags);
            writer.WriteSingle(snapshot.BloodVolumeRatio);
            writer.WriteSingle(snapshot.OxyDebt);
            writer.WriteSingle(snapshot.Toxin);
            writer.WriteSingle(snapshot.Shock);
            writer.WriteSingle(snapshot.IncomingPain);
            writer.WriteSingle(snapshot.TotalBleedingRate);
            WriteFloats(writer, snapshot.ZoneBrute);
            WriteFloats(writer, snapshot.ZoneBurn);

            int flagCount = snapshot.ZoneFlags?.Length ?? 0;
            writer.WriteUInt8Unpacked((byte)flagCount);
            for (int i = 0; i < flagCount; i++)
            {
                writer.WriteUInt8Unpacked((byte)snapshot.ZoneFlags[i]);
            }

            WriteFloats(writer, snapshot.OrganFunction);

            int severityCount = snapshot.ZoneSeverity?.Length ?? 0;
            writer.WriteUInt8Unpacked((byte)severityCount);
            for (int i = 0; i < severityCount; i++)
            {
                writer.WriteUInt8Unpacked((byte)snapshot.ZoneSeverity[i]);
            }

            writer.WriteBoolean(snapshot.Irradiated);
            writer.WriteBoolean(snapshot.InStasis);
            writer.WriteString(snapshot.Addictions ?? string.Empty);
            int reagentCount = snapshot.BloodReagentNames?.Length ?? 0;
            writer.WriteUInt8Unpacked((byte)reagentCount);
            for (int i = 0; i < reagentCount; i++)
            {
                writer.WriteString(snapshot.BloodReagentNames[i]);
                writer.WriteSingle(snapshot.BloodReagentMl[i]);
            }
        }

        public static HealthScanSnapshot ReadHealthScanSnapshot(this Reader reader)
        {
            var snapshot = new HealthScanSnapshot
            {
                MachineObjectId = reader.ReadInt32(),
                InterfaceId = reader.ReadStringAllocated(),
                ModelLabel = reader.ReadStringAllocated(),
                DeviceTitle = reader.ReadStringAllocated(),
                SubjectName = reader.ReadStringAllocated(),
                Live = reader.ReadBoolean(),
                State = (HealthState)reader.ReadUInt8Unpacked(),
                IsConscious = reader.ReadBoolean(),
                IsCardiacArrest = reader.ReadBoolean(),
                CriticalFlags = (HealthCriticalFlags)reader.ReadUInt8Unpacked(),
                BloodVolumeRatio = reader.ReadSingle(),
                OxyDebt = reader.ReadSingle(),
                Toxin = reader.ReadSingle(),
                Shock = reader.ReadSingle(),
                IncomingPain = reader.ReadSingle(),
                TotalBleedingRate = reader.ReadSingle(),
                ZoneBrute = ReadFloats(reader),
                ZoneBurn = ReadFloats(reader),
            };

            snapshot.ZoneFlags = new HealthScanZoneFlags[reader.ReadUInt8Unpacked()];
            for (int i = 0; i < snapshot.ZoneFlags.Length; i++)
            {
                snapshot.ZoneFlags[i] = (HealthScanZoneFlags)reader.ReadUInt8Unpacked();
            }

            snapshot.OrganFunction = ReadFloats(reader);

            snapshot.ZoneSeverity = new WoundSeverity[reader.ReadUInt8Unpacked()];
            for (int i = 0; i < snapshot.ZoneSeverity.Length; i++)
            {
                snapshot.ZoneSeverity[i] = (WoundSeverity)reader.ReadUInt8Unpacked();
            }

            snapshot.Irradiated = reader.ReadBoolean();
            snapshot.InStasis = reader.ReadBoolean();
            snapshot.Addictions = reader.ReadStringAllocated();
            int reagentCount = reader.ReadUInt8Unpacked();
            snapshot.BloodReagentNames = new string[reagentCount];
            snapshot.BloodReagentMl = new float[reagentCount];
            for (int i = 0; i < reagentCount; i++)
            {
                snapshot.BloodReagentNames[i] = reader.ReadStringAllocated();
                snapshot.BloodReagentMl[i] = reader.ReadSingle();
            }

            return snapshot;
        }

        private static void WriteFloats(Writer writer, float[] values)
        {
            int count = values?.Length ?? 0;
            writer.WriteUInt8Unpacked((byte)count);
            for (int i = 0; i < count; i++)
            {
                writer.WriteSingle(values[i]);
            }
        }

        private static float[] ReadFloats(Reader reader)
        {
            float[] values = new float[reader.ReadUInt8Unpacked()];
            for (int i = 0; i < values.Length; i++)
            {
                values[i] = reader.ReadSingle();
            }

            return values;
        }
    }
}
