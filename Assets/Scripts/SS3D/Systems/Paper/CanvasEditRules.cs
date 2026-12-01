using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace SS3D.Systems.Paper
{
    /// <summary>What a writing utensil lets you do to a page.</summary>
    [Flags]
    public enum WritingModes : byte
    {
        None = 0,

        /// <summary>Type into a box in your handwriting.</summary>
        Text = 1,

        /// <summary>Draw freehand.</summary>
        Freehand = 2,

        /// <summary>Draw straight lines.</summary>
        Line = 4,

        /// <summary>Stamp the utensil's image.</summary>
        Stamp = 8,
    }

    /// <summary>The server's view of the utensil an edit is made with. Ink, sizes and the stamp come from here, never from the client.</summary>
    public readonly struct UtensilSpec
    {
        public readonly WritingModes Modes;
        public readonly Color32 Ink;
        public readonly byte StrokeWidth;
        public readonly byte TextSize;
        public readonly byte Stamp;

        public UtensilSpec(WritingModes modes, Color32 ink, byte strokeWidth, byte textSize, byte stamp)
        {
            Modes = modes;
            Ink = ink;
            StrokeWidth = strokeWidth;
            TextSize = textSize;
            Stamp = stamp;
        }

        public bool Allows(CanvasOpKind kind) => kind switch
        {
            CanvasOpKind.Text => (Modes & WritingModes.Text) != 0,
            CanvasOpKind.Stroke => (Modes & WritingModes.Freehand) != 0,
            CanvasOpKind.Line => (Modes & WritingModes.Line) != 0,
            CanvasOpKind.Stamp => (Modes & WritingModes.Stamp) != 0,
            _ => false,
        };
    }

    /// <summary>
    /// The server's check on a Confirm: which of the client's draft edits are kept, and how they are corrected. The
    /// client only chooses where things go and what text says. The utensil sets ink, widths, text size and stamp;
    /// the writer's handwriting sets the font. Anything over a <see cref="CanvasLimits"/> cap refuses the whole
    /// Confirm rather than cutting the page off part way.
    /// </summary>
    public static class CanvasEditRules
    {
        public static bool TryAccept(
            IReadOnlyList<CanvasOp> committed,
            IReadOnlyList<CanvasOp> draft,
            UtensilSpec utensil,
            byte handwriting,
            ushort pageWidth,
            ushort pageHeight,
            List<CanvasOp> accepted,
            out string refusal)
        {
            accepted.Clear();
            refusal = null;

            if (draft.Count == 0)
            {
                refusal = "Nothing to confirm.";
                return false;
            }

            if (draft.Count > CanvasLimits.MaxOpsPerCommit)
            {
                refusal = "That's too much at once.";
                return false;
            }

            foreach (CanvasOp op in draft)
            {
                if (!utensil.Allows(op.Kind))
                {
                    refusal = "You can't do that with this.";
                    accepted.Clear();
                    return false;
                }

                CanvasOp clean = Sanitize(op, utensil, handwriting, pageWidth, pageHeight);
                if (clean != null)
                {
                    accepted.Add(clean);
                }
            }

            if (accepted.Count == 0)
            {
                refusal = "Nothing to confirm.";
                return false;
            }

            Tally(committed, out int ops, out int chars, out int points, out int stamps);
            Tally(accepted, out int newOps, out int newChars, out int newPoints, out int newStamps);
            if (ops + newOps > CanvasLimits.MaxOpsPerSide || points + newPoints > CanvasLimits.MaxPointsPerSide)
            {
                refusal = "There's no room left on this side.";
            }
            else if (chars + newChars > CanvasLimits.MaxCharsPerSide)
            {
                refusal = "There's no room left on this side for that much writing.";
            }
            else if (stamps + newStamps > CanvasLimits.MaxStampsPerSide)
            {
                refusal = "There's nowhere left to stamp.";
            }

            if (refusal != null)
            {
                accepted.Clear();
                return false;
            }

            return true;
        }

        /// <summary>Counts a side's edits, characters, points and stamps.</summary>
        public static void Tally(IReadOnlyList<CanvasOp> ops, out int count, out int chars, out int points, out int stamps)
        {
            count = ops.Count;
            chars = 0;
            points = 0;
            stamps = 0;
            foreach (CanvasOp op in ops)
            {
                chars += op.Kind == CanvasOpKind.Text ? op.Text.Length : 0;
                points += op.Kind is CanvasOpKind.Stroke or CanvasOpKind.Line ? op.PointCount : 0;
                stamps += op.Kind == CanvasOpKind.Stamp ? 1 : 0;
            }
        }

        /// <summary>The op the server keeps, or null when there's nothing left of it (an empty box, a one-point stroke).</summary>
        private static CanvasOp Sanitize(CanvasOp op, UtensilSpec utensil, byte handwriting, ushort pageWidth, ushort pageHeight)
        {
            switch (op.Kind)
            {
                case CanvasOpKind.Text:
                {
                    string text = CleanText(op.Text);
                    if (text.Trim().Length == 0)
                    {
                        return null;
                    }

                    ushort x = Clamp(op.X, 0, pageWidth - CanvasLimits.MinBoxSide);
                    ushort y = Clamp(op.Y, 0, pageHeight - CanvasLimits.MinBoxSide);
                    ushort width = Clamp(op.Width, CanvasLimits.MinBoxSide, pageWidth - x);
                    ushort height = Clamp(op.Height, CanvasLimits.MinBoxSide, pageHeight - y);
                    byte size = (byte)Mathf.Clamp(utensil.TextSize, CanvasLimits.MinTextSize, CanvasLimits.MaxTextSize);
                    return CanvasOp.TextBox(x, y, width, height, text, handwriting, utensil.Ink, size);
                }

                case CanvasOpKind.Stroke:
                case CanvasOpKind.Line:
                {
                    int points = op.PointCount;
                    bool line = op.Kind == CanvasOpKind.Line;
                    if (points < 2 || (line && points != 2) || points > CanvasLimits.MaxPointsPerStroke)
                    {
                        return null;
                    }

                    ushort[] clamped = new ushort[points * 2];
                    for (int i = 0; i < clamped.Length; i += 2)
                    {
                        clamped[i] = Clamp(op.Points[i], 0, pageWidth);
                        clamped[i + 1] = Clamp(op.Points[i + 1], 0, pageHeight);
                    }

                    byte width = (byte)Mathf.Clamp(utensil.StrokeWidth, CanvasLimits.MinStrokeWidth, CanvasLimits.MaxStrokeWidth);
                    return line
                        ? CanvasOp.StraightLine(clamped[0], clamped[1], clamped[2], clamped[3], utensil.Ink, width)
                        : CanvasOp.FreehandStroke(clamped, utensil.Ink, width);
                }

                case CanvasOpKind.Stamp:
                    return CanvasOp.StampAt(
                        utensil.Stamp,
                        Clamp(op.X, 0, pageWidth),
                        Clamp(op.Y, 0, pageHeight),
                        (short)(((op.Rotation % 360) + 360) % 360));

                default:
                    return null;
            }
        }

        /// <summary>
        /// Where a quick stamp's centre lands: a point in <paramref name="area"/> picked by <paramref name="u"/> and
        /// <paramref name="v"/> (0–1), kept far enough in that a stamp of <paramref name="stampSize"/> stays inside the
        /// area and on the page. An area smaller than the stamp gets the stamp centred on it.
        /// </summary>
        public static Vector2 QuickStampPoint(RectInt area, Vector2 stampSize, int pageWidth, int pageHeight, float u, float v)
        {
            float halfWidth = stampSize.x * 0.5f;
            float halfHeight = stampSize.y * 0.5f;
            float minX = Mathf.Max(area.xMin + halfWidth, halfWidth);
            float maxX = Mathf.Min(area.xMax - halfWidth, pageWidth - halfWidth);
            float minY = Mathf.Max(area.yMin + halfHeight, halfHeight);
            float maxY = Mathf.Min(area.yMax - halfHeight, pageHeight - halfHeight);
            float x = minX <= maxX ? Mathf.Lerp(minX, maxX, Mathf.Clamp01(u)) : Mathf.Clamp(area.center.x, halfWidth, pageWidth - halfWidth);
            float y = minY <= maxY ? Mathf.Lerp(minY, maxY, Mathf.Clamp01(v)) : Mathf.Clamp(area.center.y, halfHeight, pageHeight - halfHeight);
            return new Vector2(Mathf.Round(x), Mathf.Round(y));
        }

        /// <summary>Drops control characters except line breaks, and caps the length. Labels draw with rich text off, so tags show as typed.</summary>
        public static string CleanText(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            StringBuilder builder = new(Math.Min(text.Length, CanvasLimits.MaxCharsPerSide));
            foreach (char c in text)
            {
                if (builder.Length >= CanvasLimits.MaxCharsPerSide)
                {
                    break;
                }

                if (c == '\n' || !char.IsControl(c))
                {
                    builder.Append(c);
                }
            }

            return builder.ToString();
        }

        private static ushort Clamp(int value, int min, int max) => (ushort)Mathf.Clamp(value, min, Math.Max(min, max));
    }
}
