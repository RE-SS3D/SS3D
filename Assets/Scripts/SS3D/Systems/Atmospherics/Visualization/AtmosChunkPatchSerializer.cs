using FishNet.Serializing;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Visualization
{
    /// <summary>
    /// Custom FishNet wire format for <see cref="AtmosChunkPatch"/>. Named to match FishNet's
    /// custom-serializer convention (Write/Read + type name as Writer/Reader extensions), same
    /// pattern as the machine interface snapshot serializers. Channels are quantized to what the
    /// atlas can show: half floats for pressure and temperature, bytes for 0..1 channels.
    /// <para>
    /// After the map id and chunk key comes a kind byte, then for a delta the changed-cell mask. Then each channel of the
    /// carried cells, in cell order, as runs (<see cref="Runs"/>): a uniform room or vacuum is a few bytes a channel, and
    /// noise costs one byte per 128 cells more than raw. <see cref="AtmosChunkPatch.WireBytes"/> is the raw size of a
    /// whole chunk, which the per-tick byte budget (Decision 10) is counted in; <see cref="MeasureBytes"/> is what a patch
    /// really costs.
    /// </para>
    /// </summary>
    public static class AtmosChunkPatchSerializer
    {
        private const byte WholeChunk = 0;
        private const byte Delta = 1;

        // Map id and chunk key at their largest (packed ints), plus the kind byte.
        private const int HeaderBytes = 16;

        // Pressure, temperature, composition, haze (vapour and smoke in one value), flow (x and z in one value), fire, mask.
        private const int Channels = 7;

        // One channel of every cell, raw, plus a control byte per value at worst.
        private const int MaxChannelBytes = AtmosChunkPatch.CellCount * 5;

        private const float UnitSteps = 254f;

        // The carried cells, one channel's values of them, and that channel encoded; main thread only, like FishNet's serializers.
        private static readonly int[] Cells = new int[AtmosChunkPatch.CellCount];
        private static readonly uint[] Values = new uint[AtmosChunkPatch.CellCount];
        private static readonly byte[] Encoded = new byte[MaxChannelBytes];

        public static void WriteAtmosChunkPatch(this Writer writer, AtmosChunkPatch patch)
        {
            writer.WriteInt32(patch.MapId);
            writer.WriteVector2Int(patch.ChunkKey);
            writer.WriteUInt8Unpacked(patch.IsDelta ? Delta : WholeChunk);
            if (patch.IsDelta)
            {
                for (int i = 0; i < AtmosChunkPatch.ChangedWords; i++)
                    writer.WriteUInt64Unpacked(patch.Changed[i]);
            }

            int count = ListCells(patch);
            for (int channel = 0; channel < Channels; channel++)
            {
                Gather(patch, channel, count);
                int length = Runs.Encode(Values, count, Width(channel), Encoded);
                writer.WriteUInt8Array(Encoded, 0, length);
            }
        }

        public static AtmosChunkPatch ReadAtmosChunkPatch(this Reader reader)
        {
            var patch = new AtmosChunkPatch
            {
                MapId = reader.ReadInt32(),
                ChunkKey = reader.ReadVector2Int(),
                Pressure = new float[AtmosChunkPatch.CellCount],
                Temperature = new float[AtmosChunkPatch.CellCount],
                Composition = new Color32[AtmosChunkPatch.CellCount],
                Haze = new ushort[AtmosChunkPatch.CellCount],
                Flow = new float[AtmosChunkPatch.CellCount * 2],
                FireIntensity = new float[AtmosChunkPatch.CellCount],
                Mask = new byte[AtmosChunkPatch.CellCount],
            };

            if (reader.ReadUInt8Unpacked() == Delta)
            {
                patch.Changed = new ulong[AtmosChunkPatch.ChangedWords];
                for (int i = 0; i < AtmosChunkPatch.ChangedWords; i++)
                    patch.Changed[i] = reader.ReadUInt64Unpacked();
            }

            int count = ListCells(patch);
            for (int channel = 0; channel < Channels; channel++)
            {
                Runs.Decode(reader, Values, count, Width(channel));
                Scatter(patch, channel, count);
            }

            return patch;
        }

        /// <summary>What <paramref name="patch"/> costs on the wire, at most: the header is counted at its largest.</summary>
        public static int MeasureBytes(AtmosChunkPatch patch)
        {
            int bytes = HeaderBytes + (patch.IsDelta ? AtmosChunkPatch.ChangedWords * 8 : 0);
            int count = ListCells(patch);
            for (int channel = 0; channel < Channels; channel++)
            {
                Gather(patch, channel, count);
                bytes += Runs.Encode(Values, count, Width(channel), Encoded);
            }

            return bytes;
        }

        // 254 steps, so packed flow's 0.5 (still air) survives exactly.
        internal static byte PackUnit(float value) => (byte)Mathf.RoundToInt(Mathf.Clamp01(value) * UnitSteps);

        internal static float UnpackUnit(byte value) => value / UnitSteps;

        private static int Width(int channel) => channel switch
        {
            0 or 1 or 3 or 4 => 2,
            2 => 4,
            _ => 1,
        };

        private static int ListCells(AtmosChunkPatch patch)
        {
            int count = 0;
            for (int cell = 0; cell < AtmosChunkPatch.CellCount; cell++)
            {
                if (patch.Carries(cell))
                    Cells[count++] = cell;
            }

            return count;
        }

        private static void Gather(AtmosChunkPatch patch, int channel, int count)
        {
            for (int i = 0; i < count; i++)
            {
                int cell = Cells[i];
                Values[i] = channel switch
                {
                    0 => Mathf.FloatToHalf(patch.Pressure[cell]),
                    1 => Mathf.FloatToHalf(patch.Temperature[cell]),
                    2 => PackColor(patch.Composition[cell]),
                    3 => patch.Haze[cell],
                    4 => (uint)(PackUnit(patch.Flow[cell * 2]) | (PackUnit(patch.Flow[cell * 2 + 1]) << 8)),
                    5 => PackUnit(patch.FireIntensity[cell]),
                    _ => patch.Mask[cell],
                };
            }
        }

        private static void Scatter(AtmosChunkPatch patch, int channel, int count)
        {
            for (int i = 0; i < count; i++)
            {
                int cell = Cells[i];
                uint value = Values[i];
                switch (channel)
                {
                    case 0:
                        patch.Pressure[cell] = Mathf.HalfToFloat((ushort)value);
                        break;
                    case 1:
                        patch.Temperature[cell] = Mathf.HalfToFloat((ushort)value);
                        break;
                    case 2:
                        patch.Composition[cell] = new Color32((byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24));
                        break;
                    case 3:
                        patch.Haze[cell] = (ushort)value;
                        break;
                    case 4:
                        patch.Flow[cell * 2] = UnpackUnit((byte)value);
                        patch.Flow[cell * 2 + 1] = UnpackUnit((byte)(value >> 8));
                        break;
                    case 5:
                        patch.FireIntensity[cell] = UnpackUnit((byte)value);
                        break;
                    default:
                        patch.Mask[cell] = (byte)value;
                        break;
                }
            }
        }

        private static uint PackColor(Color32 color) => (uint)(color.r | (color.g << 8) | (color.b << 16) | (color.a << 24));

        /// <summary>
        /// PackBits-style runs of fixed-width values. A control byte below 128 is followed by that many plus one literal
        /// values; 128 and up is one value repeated (control − 128 + 2) times. Values are little-endian, <c>width</c> bytes.
        /// </summary>
        internal static class Runs
        {
            private const int MaxLiterals = 128;
            private const int MaxRepeat = 129;

            /// <summary>Writes the first <paramref name="count"/> values into <paramref name="output"/>; returns its length.</summary>
            public static int Encode(uint[] values, int count, int width, byte[] output)
            {
                int length = 0;
                int i = 0;
                while (i < count)
                {
                    int repeat = 1;
                    while (i + repeat < count && repeat < MaxRepeat && values[i + repeat] == values[i])
                        repeat++;

                    if (repeat >= 2)
                    {
                        output[length++] = (byte)(128 + repeat - 2);
                        length = Put(values[i], width, output, length);
                        i += repeat;
                        continue;
                    }

                    // Literals until two equal values in a row start a repeat.
                    int start = i;
                    do
                        i++;
                    while (i < count && i - start < MaxLiterals && (i + 1 >= count || values[i + 1] != values[i]));

                    output[length++] = (byte)(i - start - 1);
                    for (int j = start; j < i; j++)
                        length = Put(values[j], width, output, length);
                }

                return length;
            }

            public static void Decode(Reader reader, uint[] values, int count, int width)
            {
                int i = 0;
                while (i < count)
                {
                    byte control = reader.ReadUInt8Unpacked();
                    if (control >= 128)
                    {
                        uint value = Take(reader, width);
                        int end = Mathf.Min(count, i + control - 128 + 2);
                        while (i < end)
                            values[i++] = value;
                    }
                    else
                    {
                        int end = Mathf.Min(count, i + control + 1);
                        while (i < end)
                            values[i++] = Take(reader, width);
                    }
                }
            }

            private static int Put(uint value, int width, byte[] output, int at)
            {
                for (int b = 0; b < width; b++)
                    output[at++] = (byte)(value >> (8 * b));
                return at;
            }

            private static uint Take(Reader reader, int width)
            {
                uint value = 0;
                for (int b = 0; b < width; b++)
                    value |= (uint)reader.ReadUInt8Unpacked() << (8 * b);
                return value;
            }
        }
    }
}
