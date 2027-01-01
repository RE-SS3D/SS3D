using System.Collections.Generic;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Paper;
using UnityEngine;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// What the console prints when Cargo sends for the cart (/tg/ <c>generateRequisition</c>'s form): each thing in it, who asked and
    /// paid for it, and why.
    /// </summary>
    public static class RequisitionForm
    {
        /// <summary>Lines on a side; a sheet has two.</summary>
        public const int RowsPerSide = 11;

        private const int Left = 70;
        private const int Width = 860;
        private const int Top = 190;
        private const int RowHeight = 96;

        private static readonly Color32 Ink = new(34, 34, 40, 255);
        private static readonly Color32 Faint = new(120, 118, 112, 255);

        /// <summary>The cart as the form's lines, orders alike on one.</summary>
        public static List<(string Name, string Details)> Rows(IReadOnlyList<CargoOrder> cart, SupplyCatalog catalog)
        {
            List<(string, string)> rows = new();
            List<CargoOrder> left = new(cart);
            while (left.Count > 0)
            {
                CargoOrder first = left[0];
                int amount = left.RemoveAll(order => CargoLedger.AreAlike(first, order));
                AccessLevel locked = catalog != null ? catalog.At(catalog.IndexOf(first.PackId))?.LockAccess ?? AccessLevel.None : AccessLevel.None;
                string details = $"Order #{first.Id}   Ordered by: {first.OrderedBy}";
                details += locked != AccessLevel.None ? $"   Access: {locked}" : string.Empty;
                details += first.IsPrivate ? $"   Paid privately by: {first.OrderedBy}" : string.Empty;
                details += first.ChargedTo != Department.None ? $"   Paid by: {DepartmentDisplay.GetName(first.ChargedTo)}" : string.Empty;
                details += first.Reason.Length > 0 ? $"\nReason given: {first.Reason}" : string.Empty;
                rows.Add((amount > 1 ? $"{first.PackName} ×{amount}" : first.PackName, details));
            }

            return rows;
        }

        /// <summary>Server: prints the form on a blank sheet.</summary>
        public static void ServerPrint(NetworkedCanvas sheet, IReadOnlyList<(string Name, string Details)> rows)
        {
            for (int side = 0; side < 2 && Build(rows, side, PaperSettings.Get().PrintFont, StationNames.Current) is { } page; side++)
            {
                sheet.ServerPrint(side, page);
            }

            sheet.ServerSetTitle("Requisition form");
        }

        /// <summary>One side of the form; null when nothing is left for it.</summary>
        public static List<CanvasOp> Build(IReadOnlyList<(string Name, string Details)> rows, int side, byte font, string station)
        {
            int start = side * RowsPerSide;
            if (start >= rows.Count && side > 0)
            {
                return null;
            }

            List<CanvasOp> ops = new()
            {
                CanvasOp.TextBox(Left, 60, Width, 56, station + " Supply Requisition", font, Ink, 44),
                CanvasOp.StraightLine(Left, 150, Left + Width, 150, Ink, 3),
            };
            for (int i = start; i < rows.Count && i < start + RowsPerSide; i++)
            {
                int y = Top + ((i - start) * RowHeight);
                bool isCut = side == 1 && i == start + RowsPerSide - 1 && i < rows.Count - 1;
                ops.Add(CanvasOp.TextBox(Left, (ushort)y, Width, 36, isCut ? $"...and {rows.Count - i} more" : rows[i].Name, font, Ink, 28));
                if (!isCut)
                {
                    ops.Add(CanvasOp.TextBox(Left + 30, (ushort)(y + 34), Width - 30, 56, rows[i].Details, font, Faint, 18));
                }
            }

            return ops;
        }
    }
}
