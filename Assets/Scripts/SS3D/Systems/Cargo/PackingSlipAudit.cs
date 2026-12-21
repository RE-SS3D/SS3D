#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using UnityEngine;

namespace SS3D.Systems.Cargo
{
    /// <summary>A deliberate mistake on a packing slip, for the person receiving the crate to catch.</summary>
    public enum ManifestError : byte
    {
        None = 0,

        /// <summary>The slip lists an item that was never packed.</summary>
        MissingItem = 1,

        /// <summary>The slip names a different pack than the crate's label.</summary>
        WrongPack = 2,

        /// <summary>The slip names a different orderer than the crate's label.</summary>
        WrongOrderer = 3,
    }

    public enum PaperworkOutcome : byte
    {
        /// <summary>Neither APPROVED nor DENIED on it: not graded, handed back.</summary>
        NotStamped = 0,

        /// <summary>The right call: APPROVED on a correct slip, or DENIED on a wrong one.</summary>
        Good = 1,

        /// <summary>Any approval on a wrong slip, or any denial on a correct one.</summary>
        Bad = 2,
    }

    /// <summary>What returning a stamped packing slip earns or costs.</summary>
    public readonly struct PaperworkVerdict
    {
        public readonly PaperworkOutcome Outcome;
        public readonly int Delta;
        public readonly bool Signed;
        public readonly string Summary;

        public PaperworkVerdict(PaperworkOutcome outcome, int delta, bool signed, string summary)
        {
            Outcome = outcome;
            Delta = delta;
            Signed = signed;
            Summary = summary;
        }
    }

    /// <summary>
    /// The /tg/ manifest loop's rules (cargo.md, paper.md): how often a slip comes wrong, what kinds of wrong, and
    /// how a returned slip is graded. Only approval stamps (APPROVED, or the generic RECEIVED) and DENIED count;
    /// any number of the right one is a good job, and a single one of the wrong one makes it a bad job. A good job
    /// on a correct slip earns a reward; a good job on a wrong slip refunds half the order; a bad job is a penalty.
    /// The recipient's own writing on a well-stamped slip (signing for it) adds a bonus.
    /// </summary>
    public static class PackingSlipAudit
    {
        /// <summary>The share of slips that come with a mistake. Tests may set it (0 for a correct slip, 1 for a wrong one).</summary>
        public static float ErrorChance = 1f / 20f;

        /// <summary>Pack names a wrong slip might carry instead of the real one.</summary>
        public static readonly string[] DecoyPacks =
        {
            "Party supplies", "Bureaucracy pack", "Spare toolbelts", "Emergency mops", "Assorted hats", "Novelty bike horns",
        };

        /// <summary>Names a wrong slip might carry instead of the orderer's.</summary>
        public static readonly string[] DecoyNames =
        {
            "J. Spessman", "R. Tolley", "M. Kowalski", "A. Nanotrasen", "D. Greytide", "S. Cargonia",
        };

        /// <summary>A correct slip stamped APPROVED: a tenth of the order, at least this much.</summary>
        public const int MinReward = 25;

        /// <summary>A bad stamp job: a tenth of the order, at least this much.</summary>
        public const int MinPenalty = 25;

        /// <summary>The recipient signed for it: a twentieth of the order, at least this much.</summary>
        public const int MinSignatureBonus = 15;

        public static int Reward(int cost) => Mathf.Max(MinReward, Mathf.RoundToInt(cost * 0.1f));

        public static int Refund(int cost) => Mathf.Max(0, Mathf.RoundToInt(cost * 0.5f));

        public static int Penalty(int cost) => Mathf.Max(MinPenalty, Mathf.RoundToInt(cost * 0.1f));

        public static int SignatureBonus(int cost) => Mathf.Max(MinSignatureBonus, Mathf.RoundToInt(cost * 0.05f));

        /// <summary>Grades a returned slip.</summary>
        /// <param name="error">The slip's mistake, if it has one.</param>
        /// <param name="approved">It carries an approval stamp (APPROVED or RECEIVED).</param>
        /// <param name="denied">It carries a DENIED stamp.</param>
        /// <param name="signedByRecipient">The person it was ordered by wrote or drew on it.</param>
        /// <param name="cost">The order's cost.</param>
        public static PaperworkVerdict Judge(ManifestError error, bool approved, bool denied, bool signedByRecipient, int cost)
        {
            if (!approved && !denied)
            {
                return new PaperworkVerdict(PaperworkOutcome.NotStamped, 0, false, "It needs an APPROVED or DENIED stamp first.");
            }

            bool wrong = error != ManifestError.None;
            bool good = wrong ? denied && !approved : approved && !denied;
            if (!good)
            {
                string why = wrong
                    ? "the manifest was wrong and it was approved"
                    : "the manifest was correct and it was denied";
                return new PaperworkVerdict(PaperworkOutcome.Bad, -Penalty(cost), false, $"Bad stamp job: {why}.");
            }

            int delta = wrong ? Refund(cost) : Reward(cost);
            string what = wrong ? $"good catch, {Describe(error)}" : "manifest correct";
            if (signedByRecipient)
            {
                delta += SignatureBonus(cost);
                what += ", signed for";
            }

            return new PaperworkVerdict(PaperworkOutcome.Good, delta, signedByRecipient, $"Good stamp job: {what}.");
        }

        public static string Describe(ManifestError error) => error switch
        {
            ManifestError.MissingItem => "an item was missing",
            ManifestError.WrongPack => "it named the wrong pack",
            ManifestError.WrongOrderer => "it named the wrong orderer",
            _ => "no error",
        };

        /// <summary>"+45 cr" or "-25 cr".</summary>
        public static string Credits(int delta) => (delta >= 0 ? "+" : string.Empty) + delta + " cr";
    }
}
