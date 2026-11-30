using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Paper;
using SS3D.Systems.Rounds;
using UnityEngine;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// Server: which packing slip belongs to which order, and what stamping one means. Stamping a slip APPROVED (or
    /// with the generic RECEIVED stamp) signs for the order; DENIED disputes it. Either posts a ledger line naming the
    /// stamp (never who used it) and moves the order on (<see cref="CargoLedger.MarkReceived"/>); only the first counts.
    /// </summary>
    public static class PackingSlipReceipts
    {
        public const string ApprovedFlag = "approved";
        public const string ReceivedFlag = "received";
        public const string DeniedFlag = "denied";

        private static readonly Dictionary<NetworkedCanvas, int> Slips = new();
        private static bool _listening;

        /// <summary>Server: <paramref name="canvas"/> is the packing slip for order <paramref name="orderId"/>.</summary>
        public static void Register(NetworkedCanvas canvas, int orderId)
        {
            if (canvas == null)
            {
                return;
            }

            Prune();
            Slips[canvas] = orderId;
            if (!_listening)
            {
                NetworkedCanvas.ServerFlagSet += HandleFlagSet;
                _listening = true;
            }
        }

        /// <summary>The order a slip was printed for, if it is one.</summary>
        public static bool TryGetOrder(NetworkedCanvas canvas, out int orderId) => Slips.TryGetValue(canvas, out orderId);

        private static void HandleFlagSet(NetworkedCanvas canvas, string flag, string stamper)
        {
            if (canvas == null || !Slips.TryGetValue(canvas, out int orderId))
            {
                return;
            }

            bool disputed = flag == DeniedFlag;
            if (!disputed && flag != ApprovedFlag && flag != ReceivedFlag)
            {
                return;
            }

            int seconds = SubSystems.TryGet(out RoundSubSystem rounds) ? rounds.CurrentTimerSeconds : 0;
            if (CargoLedger.Shared.MarkReceived(orderId, LabelOf(flag), disputed, seconds))
            {
                Slips.Remove(canvas);
            }
        }

        /// <summary>The word on the stamp that sets <paramref name="flag"/> ("APPROVED").</summary>
        private static string LabelOf(string flag)
        {
            foreach (PaperStampEntry entry in PaperSettings.Get().Stamps)
            {
                if (entry.Flag == flag)
                {
                    return entry.Label;
                }
            }

            return flag.ToUpperInvariant();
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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Slips.Clear();
            if (_listening)
            {
                NetworkedCanvas.ServerFlagSet -= HandleFlagSet;
                _listening = false;
            }
        }
    }
}
