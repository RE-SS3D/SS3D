#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Systems.Paper;
using UnityEngine;

namespace SS3D.Systems.Cargo
{
    /// <summary>What the server knows about a packing slip it printed: its order, and the mistake it carries, if any.</summary>
    public sealed class PackingSlipRecord
    {
        public int OrderId;
        public int Cost;

        /// <summary>The person whose writing on the slip counts as signing for it: whoever the crate is for.</summary>
        public string SignedForBy;

        public ManifestError Error;
    }

    /// <summary>
    /// Server: which sheet is which order's packing slip (cargo.md). Stamping a slip changes nothing by itself; it's
    /// graded when it's handed back at the cargo console (<see cref="PackingSlipAudit"/>), and a slip can be handed
    /// back once.
    /// </summary>
    public static class PackingSlipReceipts
    {
        public const string ApprovedFlag = "approved";
        public const string ReceivedFlag = "received";
        public const string DeniedFlag = "denied";

        private static readonly Dictionary<NetworkedCanvas, PackingSlipRecord> Slips = new();

        /// <summary>Server: <paramref name="canvas"/> is the packing slip described by <paramref name="record"/>.</summary>
        public static void Register(NetworkedCanvas canvas, PackingSlipRecord record)
        {
            if (canvas == null || record == null)
            {
                return;
            }

            Prune();
            Slips[canvas] = record;
        }

        public static bool TryGet(NetworkedCanvas canvas, out PackingSlipRecord record) => Slips.TryGetValue(canvas, out record);

        /// <summary>The order a slip was printed for, if it is one.</summary>
        public static bool TryGetOrder(NetworkedCanvas canvas, out int orderId)
        {
            bool found = Slips.TryGetValue(canvas, out PackingSlipRecord record);
            orderId = found ? record.OrderId : 0;
            return found;
        }

        /// <summary>Server: the slip was handed back and graded; it can't be handed back again.</summary>
        public static void Forget(NetworkedCanvas canvas) => Slips.Remove(canvas);

        /// <summary>Grades a slip as it stands: its approval and denial stamps, its mistake, and whether its recipient wrote on it.</summary>
        public static PaperworkVerdict Grade(NetworkedCanvas canvas, PackingSlipRecord record)
        {
            bool approved = canvas.HasFlag(ApprovedFlag) || canvas.HasFlag(ReceivedFlag);
            bool denied = canvas.HasFlag(DeniedFlag);
            bool signed = !string.IsNullOrWhiteSpace(record.SignedForBy) && canvas.ServerHasWriter(record.SignedForBy);
            return PackingSlipAudit.Judge(record.Error, approved, denied, signed, record.Cost);
        }

        /// <summary>Forgets slips that were destroyed (burned, despawned, or left behind by a past round).</summary>
        private static void Prune()
        {
            List<NetworkedCanvas> gone = null;
            foreach (NetworkedCanvas canvas in Slips.Keys)
            {
                if (canvas == null)
                {
                    (gone ??= new List<NetworkedCanvas>()).Add(canvas);
                }
            }

            if (gone == null)
            {
                return;
            }

            foreach (NetworkedCanvas canvas in gone)
            {
                Slips.Remove(canvas);
            }
        }

        [SessionReset(StateScope.Round, ResetExpect.Clears, Reason = "a round's packing slips end with the round")]
        private static int ResetStatics()
        {
            int found = Slips.Count;
            Slips.Clear();
            return found;
        }
    }
}
