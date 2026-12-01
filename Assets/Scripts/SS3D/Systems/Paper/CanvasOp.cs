using System;
using UnityEngine;

namespace SS3D.Systems.Paper
{
    /// <summary>What a canvas edit draws.</summary>
    public enum CanvasOpKind : byte
    {
        /// <summary>Typed text in a box, in the writer's handwriting.</summary>
        Text = 1,

        /// <summary>A freehand line through many points.</summary>
        Stroke = 2,

        /// <summary>A straight line between two points (the only drawing a borg can do).</summary>
        Line = 3,

        /// <summary>A stamp's image, centred on a point and turned.</summary>
        Stamp = 4,
    }

    /// <summary>
    /// One edit on a <see cref="NetworkedCanvas"/> side. A side is drawn by replaying its edits in order, so a page
    /// is a few kilobytes on the wire and in a save instead of an image. Coordinates are page units (the canvas'
    /// <see cref="NetworkedCanvas.PageWidth"/> × <see cref="NetworkedCanvas.PageHeight"/>), top-left origin.
    /// </summary>
    public sealed class CanvasOp
    {
        public CanvasOpKind Kind;

        /// <summary>Text: the box's top-left corner. Stamp: its centre.</summary>
        public ushort X;

        public ushort Y;

        /// <summary>Text only: the box's size.</summary>
        public ushort Width;

        public ushort Height;

        /// <summary>Text only.</summary>
        public string Text = string.Empty;

        /// <summary>Text only: the handwriting (a <see cref="PaperSettings"/> font id).</summary>
        public byte Font;

        /// <summary>Ink colour for text, strokes and lines.</summary>
        public Color32 Color = new(0, 0, 0, 255);

        /// <summary>Text: the font size in page units. Stroke and line: the width in page units.</summary>
        public byte Size;

        /// <summary>Stroke and line: x0, y0, x1, y1, ... in page units.</summary>
        public ushort[] Points = Array.Empty<ushort>();

        /// <summary>Stamp only: the stamp's image (a <see cref="PaperSettings"/> stamp id).</summary>
        public byte Stamp;

        /// <summary>Stamp only: turn in degrees.</summary>
        public short Rotation;

        public int PointCount => Points.Length / 2;

        public static CanvasOp TextBox(ushort x, ushort y, ushort width, ushort height, string text, byte font, Color32 color, byte size) =>
            new() { Kind = CanvasOpKind.Text, X = x, Y = y, Width = width, Height = height, Text = text ?? string.Empty, Font = font, Color = color, Size = size };

        public static CanvasOp FreehandStroke(ushort[] points, Color32 color, byte width) =>
            new() { Kind = CanvasOpKind.Stroke, Points = points ?? Array.Empty<ushort>(), Color = color, Size = width };

        public static CanvasOp StraightLine(ushort x0, ushort y0, ushort x1, ushort y1, Color32 color, byte width) =>
            new() { Kind = CanvasOpKind.Line, Points = new[] { x0, y0, x1, y1 }, Color = color, Size = width };

        public static CanvasOp StampAt(byte stamp, ushort x, ushort y, short rotation) =>
            new() { Kind = CanvasOpKind.Stamp, Stamp = stamp, X = x, Y = y, Rotation = rotation };
    }
}
