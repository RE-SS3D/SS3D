using FishNet.Serializing;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    public static class ReagentDispenserInterfaceSnapshotSerializer
    {
        public static void WriteReagentDispenserInterfaceSnapshot(this Writer writer, ReagentDispenserInterfaceSnapshot snapshot)
        {
            writer.WriteInt32(snapshot.MachineObjectId);
            writer.WriteString(snapshot.InterfaceId);
            writer.WriteString(snapshot.Subtitle);
            writer.WriteBoolean(snapshot.Drinks);
            WriteRows(writer, snapshot.Taps);
            writer.WriteSingle(snapshot.DispenseKelvin);
            writer.WriteSingle(snapshot.ChargeMl);
            writer.WriteSingle(snapshot.StoreMl);
            writer.WriteSingle(snapshot.RefillMlPerSecond);
            writer.WriteBoolean(snapshot.HasVessel);
            writer.WriteString(snapshot.VesselName);
            writer.WriteBoolean(snapshot.VesselOpen);
            writer.WriteSingle(snapshot.CapacityMl);
            writer.WriteSingle(snapshot.VolumeMl);
            writer.WriteSingle(snapshot.VesselKelvin);
            WriteRows(writer, snapshot.Contents);
            int steps = snapshot.StepsMl?.Length ?? 0;
            writer.WriteUInt8Unpacked((byte)steps);
            for (int i = 0; i < steps; i++)
            {
                writer.WriteInt32(snapshot.StepsMl[i]);
            }

            writer.WriteInt32(snapshot.StepIndex);
            writer.WriteInt32(snapshot.PouredTap);
            writer.WriteSingle(snapshot.PouredMl);
        }

        public static ReagentDispenserInterfaceSnapshot ReadReagentDispenserInterfaceSnapshot(this Reader reader)
        {
            var snapshot = new ReagentDispenserInterfaceSnapshot
            {
                MachineObjectId = reader.ReadInt32(),
                InterfaceId = reader.ReadStringAllocated(),
                Subtitle = reader.ReadStringAllocated(),
                Drinks = reader.ReadBoolean(),
                Taps = ReadRows(reader),
                DispenseKelvin = reader.ReadSingle(),
                ChargeMl = reader.ReadSingle(),
                StoreMl = reader.ReadSingle(),
                RefillMlPerSecond = reader.ReadSingle(),
                HasVessel = reader.ReadBoolean(),
                VesselName = reader.ReadStringAllocated(),
                VesselOpen = reader.ReadBoolean(),
                CapacityMl = reader.ReadSingle(),
                VolumeMl = reader.ReadSingle(),
                VesselKelvin = reader.ReadSingle(),
                Contents = ReadRows(reader),
            };

            snapshot.StepsMl = new int[reader.ReadUInt8Unpacked()];
            for (int i = 0; i < snapshot.StepsMl.Length; i++)
            {
                snapshot.StepsMl[i] = reader.ReadInt32();
            }

            snapshot.StepIndex = reader.ReadInt32();
            snapshot.PouredTap = reader.ReadInt32();
            snapshot.PouredMl = reader.ReadSingle();
            return snapshot;
        }

        private static void WriteRows(Writer writer, DispenserReagentRow[] rows)
        {
            int count = rows?.Length ?? 0;
            writer.WriteUInt8Unpacked((byte)count);
            for (int i = 0; i < count; i++)
            {
                writer.WriteString(rows[i].Name);
                Color32 c = rows[i].Color;
                writer.WriteUInt8Unpacked(c.r);
                writer.WriteUInt8Unpacked(c.g);
                writer.WriteUInt8Unpacked(c.b);
                writer.WriteSingle(rows[i].Ml);
            }
        }

        private static DispenserReagentRow[] ReadRows(Reader reader)
        {
            var rows = new DispenserReagentRow[reader.ReadUInt8Unpacked()];
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i].Name = reader.ReadStringAllocated();
                rows[i].Color = new Color32(reader.ReadUInt8Unpacked(), reader.ReadUInt8Unpacked(), reader.ReadUInt8Unpacked(), 255);
                rows[i].Ml = reader.ReadSingle();
            }

            return rows;
        }
    }
}
