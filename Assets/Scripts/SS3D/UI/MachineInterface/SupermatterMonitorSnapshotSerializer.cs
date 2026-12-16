using FishNet.Serializing;

namespace SS3D.UI.MachineInterface
{
    public static class SupermatterMonitorSnapshotSerializer
    {
        public static void WriteSupermatterMonitorSnapshot(this Writer writer, SupermatterMonitorSnapshot snapshot)
        {
            writer.WriteInt32(snapshot.MachineObjectId);
            writer.WriteString(snapshot.InterfaceId);
            writer.WriteString(snapshot.ModelLabel);
            writer.WriteString(snapshot.Subtitle);
            writer.WriteBoolean(snapshot.Powered);
            writer.WriteBoolean(snapshot.HasCrystal);
            writer.WriteUInt8Unpacked(snapshot.Status);
            writer.WriteSingle(snapshot.IntegrityPercent);
            writer.WriteSingle(snapshot.InternalEnergy);
            writer.WriteSingle(snapshot.ArcPowerWatts);
            writer.WriteSingle(snapshot.Moles);
            writer.WriteSingle(snapshot.TemperatureKelvin);
            writer.WriteSingle(snapshot.TemperatureLimitKelvin);
            writer.WriteSingle(snapshot.WasteMultiplier);
            writer.WriteSingle(snapshot.CountdownSeconds);
            WriteFactors(writer, snapshot.IntegrityFactors);
            WriteFactors(writer, snapshot.EnergyFactors);
            WriteFactors(writer, snapshot.ArcFactors);
            WriteFactors(writer, snapshot.LimitFactors);
            WriteFactors(writer, snapshot.WasteFactors);
            GasPanelSnapshotSerializer.WriteGasRows(writer, snapshot.Gases);

            int count = snapshot.Fractions?.Length ?? 0;
            writer.WriteUInt8Unpacked((byte)count);
            for (int i = 0; i < count; i++)
            {
                writer.WriteSingle(snapshot.Fractions[i]);
            }
        }

        public static SupermatterMonitorSnapshot ReadSupermatterMonitorSnapshot(this Reader reader)
        {
            var snapshot = new SupermatterMonitorSnapshot
            {
                MachineObjectId = reader.ReadInt32(),
                InterfaceId = reader.ReadStringAllocated(),
                ModelLabel = reader.ReadStringAllocated(),
                Subtitle = reader.ReadStringAllocated(),
                Powered = reader.ReadBoolean(),
                HasCrystal = reader.ReadBoolean(),
                Status = reader.ReadUInt8Unpacked(),
                IntegrityPercent = reader.ReadSingle(),
                InternalEnergy = reader.ReadSingle(),
                ArcPowerWatts = reader.ReadSingle(),
                Moles = reader.ReadSingle(),
                TemperatureKelvin = reader.ReadSingle(),
                TemperatureLimitKelvin = reader.ReadSingle(),
                WasteMultiplier = reader.ReadSingle(),
                CountdownSeconds = reader.ReadSingle(),
                IntegrityFactors = ReadFactors(reader),
                EnergyFactors = ReadFactors(reader),
                ArcFactors = ReadFactors(reader),
                LimitFactors = ReadFactors(reader),
                WasteFactors = ReadFactors(reader),
                Gases = GasPanelSnapshotSerializer.ReadGasRows(reader),
            };

            snapshot.Fractions = new float[reader.ReadUInt8Unpacked()];
            for (int i = 0; i < snapshot.Fractions.Length; i++)
            {
                snapshot.Fractions[i] = reader.ReadSingle();
            }

            return snapshot;
        }

        private static void WriteFactors(Writer writer, SupermatterMonitorFactor[] factors)
        {
            int count = factors?.Length ?? 0;
            writer.WriteUInt8Unpacked((byte)count);
            for (int i = 0; i < count; i++)
            {
                writer.WriteString(factors[i].Name);
                writer.WriteSingle(factors[i].Value);
            }
        }

        private static SupermatterMonitorFactor[] ReadFactors(Reader reader)
        {
            var factors = new SupermatterMonitorFactor[reader.ReadUInt8Unpacked()];
            for (int i = 0; i < factors.Length; i++)
            {
                factors[i] = new SupermatterMonitorFactor { Name = reader.ReadStringAllocated(), Value = reader.ReadSingle() };
            }

            return factors;
        }
    }
}
