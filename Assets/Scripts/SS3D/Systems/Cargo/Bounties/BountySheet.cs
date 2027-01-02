using System.Collections.Generic;
using SS3D.Systems.Paper;
using UnityEngine;

namespace SS3D.Systems.Cargo.Bounties
{
    /// <summary>The station's bounties on a sheet of paper, to pin up (/tg/ <c>print_sheet</c>).</summary>
    public static class BountySheet
    {
        /// <summary>As many as fit on a side; there are never more than ten and a few on the list.</summary>
        public const int MaxRows = 13;

        private const int Left = 70;
        private const int Width = 860;
        private const int Top = 150;
        private const int RowHeight = 84;

        private static readonly Color32 Ink = new(34, 34, 40, 255);
        private static readonly Color32 Faint = new(120, 118, 112, 255);

        public static List<CanvasOp> Build(IReadOnlyList<Bounty> bounties, byte font)
        {
            List<CanvasOp> ops = new()
            {
                CanvasOp.TextBox(Left, 60, Width, 56, "Nanotrasen Cargo Bounties", font, Ink, 44),
                CanvasOp.StraightLine(Left, 130, Left + Width, 130, Ink, 3),
            };
            for (int i = 0; i < bounties.Count && i < MaxRows; i++)
            {
                Bounty bounty = bounties[i];
                int y = Top + (i * RowHeight);
                ops.Add(CanvasOp.TextBox(Left, (ushort)y, Width, 40, bounty.Name, font, Ink, 30));
                ops.Add(CanvasOp.TextBox(Left + 30, (ushort)(y + 38), Width - 30, 34,
                    $"Quantity: {bounty.Quantity}   Reward: {bounty.Reward} cr   Cut: {bounty.Payout} cr", font, Faint, 24));
            }

            return ops;
        }
    }
}
