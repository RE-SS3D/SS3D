#pragma warning disable SS3D0014 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt N1)
using FishNet.Serializing;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// Gas table and line readings inside machine snapshots. Fractions go as one byte each: a panel
    /// shows a tenth of a percent at best.
    /// </summary>
    public static class GasPanelSnapshotSerializer
    {
        private const float FractionScale = 250f;

        public static void WriteGasRows(Writer writer, GasPanelRow[] rows)
        {
            int count = rows?.Length ?? 0;
            writer.WriteUInt8Unpacked((byte)count);
            for (int i = 0; i < count; i++)
            {
                GasPanelRow row = rows[i];
                writer.WriteUInt8Unpacked(row.Id);
                writer.WriteString(row.Symbol);
                writer.WriteString(row.Name);
                writer.WriteUInt8Unpacked(row.Color.r);
                writer.WriteUInt8Unpacked(row.Color.g);
                writer.WriteUInt8Unpacked(row.Color.b);
                writer.WriteBoolean(row.Toxic);
            }
        }

        public static GasPanelRow[] ReadGasRows(Reader reader)
        {
            var rows = new GasPanelRow[reader.ReadUInt8Unpacked()];
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i] = new GasPanelRow
                {
                    Id = reader.ReadUInt8Unpacked(),
                    Symbol = reader.ReadStringAllocated(),
                    Name = reader.ReadStringAllocated(),
                    Color = new Color32(reader.ReadUInt8Unpacked(), reader.ReadUInt8Unpacked(), reader.ReadUInt8Unpacked(), 255),
                    Toxic = reader.ReadBoolean(),
                };
            }

            return rows;
        }

        public static void WriteLine(Writer writer, GasLineReading reading)
        {
            writer.WriteSingle(reading.PressureKpa);
            int count = reading.Fractions?.Length ?? 0;
            writer.WriteUInt8Unpacked((byte)count);
            for (int i = 0; i < count; i++)
            {
                writer.WriteUInt8Unpacked((byte)Mathf.RoundToInt(Mathf.Clamp01(reading.Fractions[i]) * FractionScale));
            }
        }

        public static GasLineReading ReadLine(Reader reader)
        {
            var reading = new GasLineReading { PressureKpa = reader.ReadSingle() };
            reading.Fractions = new float[reader.ReadUInt8Unpacked()];
            for (int i = 0; i < reading.Fractions.Length; i++)
            {
                reading.Fractions[i] = reader.ReadUInt8Unpacked() / FractionScale;
            }

            return reading;
        }
    }
}
