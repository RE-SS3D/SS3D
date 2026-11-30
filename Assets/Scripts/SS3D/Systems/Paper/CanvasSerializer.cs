using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace SS3D.Systems.Paper
{
    /// <summary>
    /// Packs a canvas side's edits into the compact, versioned byte form that goes over the network and into saves,
    /// and reads it back. Reading never trusts the bytes: every count is checked against what is left before
    /// anything is allocated, so a malformed or hostile blob fails cleanly instead of allocating or throwing.
    /// </summary>
    public static class CanvasSerializer
    {
        /// <summary>Bump when the layout changes; <see cref="TryUnpack"/> refuses other versions.</summary>
        public const byte Version = 1;

        private static readonly UTF8Encoding Utf8 = new(false, false);

        /// <summary>A side with no edits.</summary>
        public static byte[] Empty() => Pack(Array.Empty<CanvasOp>());

        public static byte[] Pack(IReadOnlyList<CanvasOp> ops)
        {
            using MemoryStream stream = new();
            using BinaryWriter writer = new(stream);
            writer.Write(Version);
            writer.Write((ushort)ops.Count);
            foreach (CanvasOp op in ops)
            {
                writer.Write((byte)op.Kind);
                switch (op.Kind)
                {
                    case CanvasOpKind.Text:
                        writer.Write(op.X);
                        writer.Write(op.Y);
                        writer.Write(op.Width);
                        writer.Write(op.Height);
                        writer.Write(op.Font);
                        WriteColor(writer, op.Color);
                        writer.Write(op.Size);
                        byte[] text = Utf8.GetBytes(op.Text ?? string.Empty);
                        writer.Write((ushort)text.Length);
                        writer.Write(text);
                        break;
                    case CanvasOpKind.Stroke:
                    case CanvasOpKind.Line:
                        WriteColor(writer, op.Color);
                        writer.Write(op.Size);
                        writer.Write((ushort)op.PointCount);
                        for (int i = 0; i < op.PointCount * 2; i++)
                        {
                            writer.Write(op.Points[i]);
                        }

                        break;
                    case CanvasOpKind.Stamp:
                        writer.Write(op.Stamp);
                        writer.Write(op.X);
                        writer.Write(op.Y);
                        writer.Write(op.Rotation);
                        break;
                    default:
                        throw new ArgumentOutOfRangeException(nameof(ops), op.Kind, "Unknown canvas op");
                }
            }

            writer.Flush();
            return stream.ToArray();
        }

        /// <summary>
        /// One commit covering several sides: a count, then per side its index, length and <see cref="Pack"/>ed ops.
        /// Sides with no ops are left out.
        /// </summary>
        public static byte[] PackCommit(IReadOnlyList<IReadOnlyList<CanvasOp>> drafts)
        {
            using MemoryStream stream = new();
            using BinaryWriter writer = new(stream);
            byte count = 0;
            for (int side = 0; side < drafts.Count; side++)
            {
                count += drafts[side] != null && drafts[side].Count > 0 ? (byte)1 : (byte)0;
            }

            writer.Write(count);
            for (int side = 0; side < drafts.Count; side++)
            {
                if (drafts[side] == null || drafts[side].Count == 0)
                {
                    continue;
                }

                byte[] packed = Pack(drafts[side]);
                writer.Write((byte)side);
                writer.Write((ushort)packed.Length);
                writer.Write(packed);
            }

            writer.Flush();
            return stream.ToArray();
        }

        /// <summary>Splits a <see cref="PackCommit"/> blob into (side, packed ops). False for anything malformed or a side named twice.</summary>
        public static bool TryUnpackCommit(byte[] data, List<KeyValuePair<int, byte[]>> sides)
        {
            sides.Clear();
            int position = 0;
            if (data == null || !TryReadByte(data, ref position, out byte count))
            {
                return false;
            }

            for (int n = 0; n < count; n++)
            {
                if (!TryReadByte(data, ref position, out byte side) || !TryReadUShort(data, ref position, out ushort length) || position + length > data.Length)
                {
                    sides.Clear();
                    return false;
                }

                foreach (KeyValuePair<int, byte[]> existing in sides)
                {
                    if (existing.Key == side)
                    {
                        sides.Clear();
                        return false;
                    }
                }

                byte[] packed = new byte[length];
                Array.Copy(data, position, packed, 0, length);
                position += length;
                sides.Add(new KeyValuePair<int, byte[]>(side, packed));
            }

            if (position != data.Length)
            {
                sides.Clear();
                return false;
            }

            return true;
        }

        /// <summary>Reads a packed side. False (and no ops) for anything malformed, truncated or of another version.</summary>
        public static bool TryUnpack(byte[] data, List<CanvasOp> ops)
        {
            ops.Clear();
            if (data == null || data.Length < 3 || data[0] != Version)
            {
                return false;
            }

            int position = 1;
            if (!TryReadUShort(data, ref position, out ushort count))
            {
                return false;
            }

            for (int n = 0; n < count; n++)
            {
                if (!TryReadByte(data, ref position, out byte kind))
                {
                    ops.Clear();
                    return false;
                }

                CanvasOp op = new() { Kind = (CanvasOpKind)kind };
                bool ok = op.Kind switch
                {
                    CanvasOpKind.Text => TryReadText(data, ref position, op),
                    CanvasOpKind.Stroke or CanvasOpKind.Line => TryReadPoints(data, ref position, op),
                    CanvasOpKind.Stamp => TryReadStamp(data, ref position, op),
                    _ => false,
                };

                if (!ok)
                {
                    ops.Clear();
                    return false;
                }

                ops.Add(op);
            }

            if (position != data.Length)
            {
                ops.Clear();
                return false;
            }

            return true;
        }

        private static bool TryReadText(byte[] data, ref int position, CanvasOp op)
        {
            if (!TryReadUShort(data, ref position, out op.X) || !TryReadUShort(data, ref position, out op.Y)
                || !TryReadUShort(data, ref position, out op.Width) || !TryReadUShort(data, ref position, out op.Height)
                || !TryReadByte(data, ref position, out op.Font) || !TryReadColor(data, ref position, out op.Color)
                || !TryReadByte(data, ref position, out op.Size) || !TryReadUShort(data, ref position, out ushort length)
                || data.Length - position < length)
            {
                return false;
            }

            op.Text = Utf8.GetString(data, position, length);
            position += length;
            return true;
        }

        private static bool TryReadPoints(byte[] data, ref int position, CanvasOp op)
        {
            if (!TryReadColor(data, ref position, out op.Color) || !TryReadByte(data, ref position, out op.Size)
                || !TryReadUShort(data, ref position, out ushort pointCount) || data.Length - position < pointCount * 4)
            {
                return false;
            }

            op.Points = new ushort[pointCount * 2];
            for (int i = 0; i < op.Points.Length; i++)
            {
                TryReadUShort(data, ref position, out op.Points[i]);
            }

            return true;
        }

        private static bool TryReadStamp(byte[] data, ref int position, CanvasOp op)
        {
            if (!TryReadByte(data, ref position, out op.Stamp) || !TryReadUShort(data, ref position, out op.X)
                || !TryReadUShort(data, ref position, out op.Y) || !TryReadUShort(data, ref position, out ushort rotation))
            {
                return false;
            }

            op.Rotation = unchecked((short)rotation);
            return true;
        }

        private static void WriteColor(BinaryWriter writer, Color32 color)
        {
            writer.Write(color.r);
            writer.Write(color.g);
            writer.Write(color.b);
            writer.Write(color.a);
        }

        private static bool TryReadColor(byte[] data, ref int position, out Color32 color)
        {
            color = default;
            if (data.Length - position < 4)
            {
                return false;
            }

            color = new Color32(data[position], data[position + 1], data[position + 2], data[position + 3]);
            position += 4;
            return true;
        }

        private static bool TryReadByte(byte[] data, ref int position, out byte value)
        {
            value = 0;
            if (position >= data.Length)
            {
                return false;
            }

            value = data[position++];
            return true;
        }

        private static bool TryReadUShort(byte[] data, ref int position, out ushort value)
        {
            value = 0;
            if (data.Length - position < 2)
            {
                return false;
            }

            value = (ushort)(data[position] | (data[position + 1] << 8));
            position += 2;
            return true;
        }
    }
}
