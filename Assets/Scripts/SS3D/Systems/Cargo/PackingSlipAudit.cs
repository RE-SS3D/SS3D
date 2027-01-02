#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Cargo
{
    /// <summary>The deliberate mistakes on a packing slip, for the person receiving the crate to catch. One can have several.</summary>
    [Flags]
    public enum ManifestError : byte
    {
        None = 0,

        /// <summary>The slip names another station as the destination.</summary>
        WrongStation = 1 << 0,

        /// <summary>The slip leaves out things that are in the crate.</summary>
        Unlisted = 1 << 1,

        /// <summary>The slip lists things that were never packed.</summary>
        MissingItem = 1 << 2,
    }

    public enum PaperworkOutcome : byte
    {
        /// <summary>Neither APPROVED nor DENIED on it: not graded.</summary>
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
        public readonly string Summary;

        public PaperworkVerdict(PaperworkOutcome outcome, int delta, string summary)
        {
            Outcome = outcome;
            Delta = delta;
            Summary = summary;
        }
    }

    /// <summary>
    /// The /tg/ manifest loop's rules (cargo.md, paper.md): how often a slip comes wrong, what kinds of wrong, and
    /// how a returned slip is graded. Only approval stamps (APPROVED, or the generic RECEIVED) and DENIED count;
    /// any number of the right one is a good job, and a single one of the wrong one makes it a bad job. A good job
    /// on a correct slip earns a reward; a good job on a wrong slip refunds the order and more; a bad job is a penalty.
    /// </summary>
    public static class PackingSlipAudit
    {
        /// <summary>How often each kind of mistake is made. Tests may set it (0 for a correct slip, 1 for a wrong one).</summary>
        public static float ErrorChance = 1f / 20f;

        /// <summary>/tg/ <c>STATION_RENAME_TIME_LIMIT</c>: the station's name is always right this far into the round.</summary>
        private const int SureOfNameSeconds = 300;

        // /tg/ exports/manifest.dm: shares of the order's price, and the most each comes to.
        private const float RewardShare = 0.12f;
        private const int MostReward = 120;
        private const float CatchShare = 0.24f;
        private const int MostCatch = 240;
        private const float PenaltyShare = 0.48f;
        private const int MostPenalty = 480;

        /// <summary>A correct slip stamped APPROVED.</summary>
        public static int Reward(int cost) => Share(cost, RewardShare, MostReward);

        /// <summary>A wrong slip stamped DENIED: the order's price back, and something for catching it.</summary>
        public static int Refund(int cost) => cost + Share(cost, CatchShare, MostCatch);

        /// <summary>A bad stamp job.</summary>
        public static int Penalty(int cost) => Share(cost, PenaltyShare, MostPenalty);

        /// <summary>Grades a returned slip.</summary>
        /// <param name="error">The slip's mistake, if it has one.</param>
        /// <param name="approved">It carries an approval stamp (APPROVED or RECEIVED).</param>
        /// <param name="denied">It carries a DENIED stamp.</param>
        /// <param name="cost">The order's cost.</param>
        public static PaperworkVerdict Judge(ManifestError error, bool approved, bool denied, int cost)
        {
            if (!approved && !denied)
            {
                return new PaperworkVerdict(PaperworkOutcome.NotStamped, 0, "It has no APPROVED or DENIED stamp.");
            }

            bool wrong = error != ManifestError.None;
            bool good = wrong ? denied && !approved : approved && !denied;
            if (!good)
            {
                string why = wrong
                    ? "the manifest was wrong and it was approved"
                    : "the manifest was correct and it was denied";
                return new PaperworkVerdict(PaperworkOutcome.Bad, -Penalty(cost), $"Bad stamp job: {why}.");
            }

            string what = wrong ? $"good catch, {Describe(error)}" : "manifest correct";
            return new PaperworkVerdict(PaperworkOutcome.Good, wrong ? Refund(cost) : Reward(cost), $"Good stamp job: {what}.");
        }

        /// <summary>
        /// Rolls the mistakes of a new slip as /tg/ does (<c>order.dm</c>): each kind by itself, but never things left off the slip and
        /// things left out of the crate at once, which could be the same things.
        /// </summary>
        /// <param name="canMisname">The station's name can be wrong.</param>
        /// <param name="canUnlist">Things can be left off the slip.</param>
        /// <param name="canLose">Things can be left out of the crate.</param>
        /// <param name="chance">Whether something that happens this often happens now.</param>
        public static ManifestError Roll(bool canMisname, bool canUnlist, bool canLose, Func<float, bool> chance)
        {
            ManifestError error = chance(ErrorChance) && canMisname ? ManifestError.WrongStation : ManifestError.None;
            if (chance(ErrorChance))
            {
                return canUnlist ? error | ManifestError.Unlisted : error;
            }

            return chance(ErrorChance) && canLose ? error | ManifestError.MissingItem : error;
        }

        /// <summary>Whether the round is old enough for a slip to get the station's name wrong.</summary>
        public static bool CanMisname(int roundSeconds) => roundSeconds > SureOfNameSeconds;

        /// <summary>How many of <paramref name="packed"/> things are never packed: a tenth, and at least one.</summary>
        public static int Lost(int packed) => Mathf.Min(packed, Mathf.Max(1, Mathf.FloorToInt(packed * 0.1f)));

        /// <summary>The most that can be left off the slip of <paramref name="packed"/> things: half of them, and at least one.</summary>
        public static int MostUnlisted(int packed) => Mathf.Max(1, packed / 2);

        public static string Describe(ManifestError error)
        {
            List<string> mistakes = new();
            if ((error & ManifestError.WrongStation) != 0)
            {
                mistakes.Add("it was for another station");
            }

            if ((error & ManifestError.Unlisted) != 0)
            {
                mistakes.Add("it left things out");
            }

            if ((error & ManifestError.MissingItem) != 0)
            {
                mistakes.Add("something was missing");
            }

            return mistakes.Count > 0 ? string.Join(" and ", mistakes) : "no error";
        }

        private static int Share(int cost, float share, int most) => Mathf.Min(most, Mathf.RoundToInt(cost * share));
    }
}
