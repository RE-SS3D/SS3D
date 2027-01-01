using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Paper
{
    /// <summary>What a packing slip lists: the order, who ordered and approved it, the crate and its contents.</summary>
    public sealed class PackingSlipData
    {
        public int OrderId;
        public string PackName;
        public int Cost;
        public string OrderedBy;

        /// <summary>Who Cargo ordered it for; empty when that is whoever ordered it.</summary>
        public string Recipient;

        /// <summary>Why it was asked for; empty without a reason.</summary>
        public string Reason;

        /// <summary>The department whose budget paid; empty when that is Cargo's.</summary>
        public string PaidBy;

        /// <summary>Who approved it at the console; empty when Cargo ordered it itself.</summary>
        public string ApprovedBy;

        public string Crate;
        public bool Secure;
        public int ShippedAtSeconds;

        /// <summary>The contents, counted, in catalog order.</summary>
        public List<KeyValuePair<string, int>> Lines = new();
    }

    /// <summary>
    /// Lays out an informal packing slip as canvas edits on a page (1000 × 1313): a dark header band with the
    /// Nanotrasen script (F-01) and "PACKING SLIP", the order details, a checklist of the contents with a box to
    /// tick for each, instructions, a signature line, a box to stamp in, and fine print. Real text is Courier Prime
    /// (the print font); F-01 and F-02 are decoration only. The server prints it (<see cref="NetworkedCanvas.ServerPrint"/>);
    /// it stays well inside a side's caps so there's room left to write and stamp on it.
    /// </summary>
    public static class PackingSlip
    {
        /// <summary>F-01 and F-02's font ids in <see cref="PaperSettings"/>.</summary>
        public const byte ScriptFont = 10;
        public const byte ScriptFontAlt = 11;

        /// <summary>Content rows that fit above the stamp box; past that, the last row says how many more.</summary>
        public const int MaxRows = 7;

        /// <summary>The box to stamp in, in page units (where a receipt stamp goes).</summary>
        public static readonly RectInt StampBox = new(560, 950, 370, 280);

        private const int Left = 70;
        private const int Right = 930;
        private const int RowTop = 540;
        private const int RowHeight = 46;
        private const int NotesBottom = 920;

        private static readonly Color32 Ink = new(34, 34, 40, 255);
        private static readonly Color32 Faint = new(120, 118, 112, 255);
        private static readonly Color32 Band = new(38, 46, 66, 255);
        private static readonly Color32 OnBand = new(244, 241, 232, 255);
        private static readonly Color32 Rule = new(160, 156, 148, 255);

        public static List<CanvasOp> Build(PackingSlipData data, byte printFont)
        {
            List<CanvasOp> ops = new();

            // The header: a dark band, the company in its own script, and what this is.
            ops.Add(CanvasOp.StraightLine(Left, 110, Right, 110, Band, 90));
            ops.Add(CanvasOp.TextBox(Left + 22, 84, 520, 56, "NANOTRASEN SUPPLY", ScriptFont, OnBand, 38));
            ops.Add(CanvasOp.TextBox(Right - 300, 86, 290, 56, "PACKING SLIP", printFont, OnBand, 40));
            ops.Add(CanvasOp.TextBox(Left, 170, Right - Left, 30, "Form NT-SUP-114  -  keep with the shipment", printFont, Faint, 22));

            // The order: three rows of two labelled fields.
            string approved = string.IsNullOrWhiteSpace(data.ApprovedBy) ? "Cargo" : data.ApprovedBy;
            string crate = string.IsNullOrWhiteSpace(data.Crate) ? "Standard" : data.Crate;
            Field(ops, printFont, Left, 215, "ORDER NO.", $"#{data.OrderId:0000}");
            Field(ops, printFont, 520, 215, "ORDERED BY", Clip(data.OrderedBy, 22));
            Field(ops, printFont, Left, 295, "PACK", Clip(data.PackName, 22));
            // Cargo approved what it orders for somebody, so their name takes the place.
            bool forAnother = !string.IsNullOrWhiteSpace(data.Recipient);
            Field(ops, printFont, 520, 295, forAnother ? "DELIVER TO" : "APPROVED BY", Clip(forAnother ? data.Recipient : approved, 22));
            Field(ops, printFont, Left, 375, "CRATE", Clip(data.Secure ? crate + ", secure" : crate, 22));
            Field(ops, printFont, 520, 375, "SHIPPED", "Shift time " + Clock(data.ShippedAtSeconds));
            ops.Add(CanvasOp.StraightLine(Left, 470, Right, 470, Rule, 3));

            // The contents, with a box to tick for each line.
            ops.Add(CanvasOp.TextBox(Left, 484, 100, 30, "QTY", printFont, Faint, 22));
            ops.Add(CanvasOp.TextBox(Left + 120, 484, 500, 30, "ITEM", printFont, Faint, 22));
            ops.Add(CanvasOp.TextBox(Right - 110, 484, 110, 30, "CHECK", printFont, Faint, 22));
            ops.Add(CanvasOp.StraightLine(Left, 522, Right, 522, Rule, 2));

            int total = 0;
            foreach (KeyValuePair<string, int> line in data.Lines)
            {
                total += line.Value;
            }

            int shown = data.Lines.Count <= MaxRows ? data.Lines.Count : MaxRows - 1;
            int y = RowTop;
            for (int i = 0; i < shown; i++)
            {
                KeyValuePair<string, int> line = data.Lines[i];
                ops.Add(CanvasOp.TextBox(Left + 10, (ushort)y, 100, RowHeight, line.Value.ToString(), printFont, Ink, 30));
                ops.Add(CanvasOp.TextBox(Left + 120, (ushort)y, 620, RowHeight, Clip(line.Key, 32), printFont, Ink, 30));
                ops.Add(CanvasOp.TextBox(Right - 96, (ushort)y, 96, RowHeight, "[ ]", printFont, Ink, 30));
                y += RowHeight;
            }

            if (shown < data.Lines.Count)
            {
                int more = 0;
                for (int i = shown; i < data.Lines.Count; i++)
                {
                    more += data.Lines[i].Value;
                }

                ops.Add(CanvasOp.TextBox(Left + 120, (ushort)y, 620, RowHeight, $"...and {more} more (see the crate)", printFont, Faint, 26));
                y += RowHeight;
            }

            if (data.Lines.Count == 0)
            {
                ops.Add(CanvasOp.TextBox(Left + 120, (ushort)y, 620, RowHeight, "(nothing listed)", printFont, Faint, 26));
                y += RowHeight;
            }

            ops.Add(CanvasOp.StraightLine(Left, (ushort)(y + 8), Right, (ushort)(y + 8), Rule, 2));
            string paidBy = string.IsNullOrWhiteSpace(data.PaidBy) ? string.Empty : $", {data.PaidBy} budget";
            ops.Add(CanvasOp.TextBox(Left, (ushort)(y + 16), 540, 36, $"COST  {data.Cost} cr{paidBy}", printFont, Ink, 26));
            ops.Add(CanvasOp.TextBox(Right - 300, (ushort)(y + 16), 300, 36, $"TOTAL ITEMS  {total}", printFont, Ink, 26));

            // A short order leaves room above the receipt: ruled lines for notes.
            int notes = y + 80;
            if (notes + 100 <= NotesBottom)
            {
                ops.Add(CanvasOp.TextBox(Left, (ushort)notes, 300, 30, "NOTES", printFont, Faint, 20));
                if (!string.IsNullOrWhiteSpace(data.Reason))
                {
                    ops.Add(CanvasOp.TextBox(Left, (ushort)(notes + 36), Right - Left, 40, Clip(data.Reason, 52), printFont, Ink, 26));
                }

                for (int line = notes + 80; line <= NotesBottom; line += 56)
                {
                    ops.Add(CanvasOp.StraightLine(Left, (ushort)line, Right, (ushort)line, Rule, 2));
                }
            }

            // Receipt: what to do, a signature line, and the box to stamp in.
            ops.Add(CanvasOp.TextBox(Left, 960, 460, 150,
                "Check each item against the crate. Stamp APPROVED to confirm receipt, or DENIED to dispute it.",
                printFont, Ink, 24));
            ops.Add(CanvasOp.TextBox(Left, 1150, 460, 30, "Signed for by", printFont, Faint, 20));
            ops.Add(CanvasOp.StraightLine(Left, 1215, 520, 1215, Ink, 3));
            RectInt box = StampBox;
            ushort x0 = (ushort)box.xMin;
            ushort x1 = (ushort)box.xMax;
            ushort y0 = (ushort)box.yMin;
            ushort y1 = (ushort)box.yMax;
            ops.Add(CanvasOp.StraightLine(x0, y0, x1, y0, Rule, 3));
            ops.Add(CanvasOp.StraightLine(x1, y0, x1, y1, Rule, 3));
            ops.Add(CanvasOp.StraightLine(x1, y1, x0, y1, Rule, 3));
            ops.Add(CanvasOp.StraightLine(x0, y1, x0, y0, Rule, 3));
            ops.Add(CanvasOp.TextBox((ushort)(x0 + 14), (ushort)(y0 + 10), (ushort)(box.width - 28), 30, "RECEIVED - STAMP HERE", printFont, Faint, 20));

            // Fine print, in the company script.
            ops.Add(CanvasOp.TextBox(Left, 1250, Right - Left, 30,
                "ALL GOODS REMAIN PROPERTY OF NANOTRASEN UNTIL SIGNED FOR. NO REFUNDS. NO RETURNS. NO QUESTIONS.",
                ScriptFontAlt, Faint, 16));
            return ops;
        }

        /// <summary>"14:32" from a round time in seconds (hours:minutes once past an hour).</summary>
        public static string Clock(int seconds)
        {
            seconds = Mathf.Max(0, seconds);
            return seconds >= 3600
                ? $"{seconds / 3600}:{(seconds / 60) % 60:00}:{seconds % 60:00}"
                : $"{seconds / 60:00}:{seconds % 60:00}";
        }

        private static void Field(List<CanvasOp> ops, byte font, int x, int y, string label, string value)
        {
            ops.Add(CanvasOp.TextBox((ushort)x, (ushort)y, 410, 26, label, font, Faint, 20));
            ops.Add(CanvasOp.TextBox((ushort)x, (ushort)(y + 26), 410, 44, string.IsNullOrWhiteSpace(value) ? "-" : value, font, Ink, 30));
        }

        private static string Clip(string text, int length)
        {
            text = string.IsNullOrWhiteSpace(text) ? string.Empty : text.Trim();
            return text.Length <= length ? text : text.Substring(0, length - 3) + "...";
        }
    }
}
