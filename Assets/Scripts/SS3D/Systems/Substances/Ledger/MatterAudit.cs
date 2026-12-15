using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// The run-time net under SS3D0009 and SS3D0011 (2026-12_matter-model.md Decision 81 (4)). In the editor and development
    /// builds, once every <see cref="IntervalSeconds"/>, a stage that must conserve matter is wrapped in a census: every
    /// reagent's moles in every bound reservoir plus every account's balance (<see cref="MatterLedger.Census"/>), before and
    /// after. A drift past float tolerance logs an error naming the stage and the reagent, so a write that escaped the static
    /// checks (reflection, a missed type, a helper handed a raw array) fails a PlayMode scenario instead of a player's round.
    /// <para>
    /// Audited: the exchange stage (containers' heat post, the reservoirs' posts, the grant, condensation) and the floor's
    /// step. Atmos's own tick is not: its fire converts gases in a Burst job off the ledger until phase 6's reaction engine.
    /// A container's recipe converts reagents the same way, so it declares what it converted (<see cref="Declare"/>).
    /// </para>
    /// </summary>
    public static class MatterAudit
    {
        /// <summary>Seconds between audited stages.</summary>
        public const float IntervalSeconds = 5f;

        // Tolerance: an absolute floor for empty maps, and a share of the reagent's whole stock for float rounding in the cells.
        private const double LeastDrift = 1e-3d;
        private const double DriftShare = 1e-5d;

        private static readonly List<double> Before = new();
        private static readonly List<double> Reacted = new();
        private static readonly List<double> Stock = new();
        private static MatterLedger Auditing;
        private static string StageName;
        private static float NextAudit;

        /// <summary>
        /// Off in release players; tests switch it on and set <see cref="Due"/> to audit every stage. Compile symbols, not
        /// <c>Debug.isDebugBuild</c>: a station load registers reservoirs off the main thread, and Unity's property throws there.
        /// </summary>
        public static bool Enabled { get; set; } = EditorOrDevelopment;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private const bool EditorOrDevelopment = true;
#else
        private const bool EditorOrDevelopment = false;
#endif

        /// <summary>When set, every stage is audited, not one every <see cref="IntervalSeconds"/> (tests).</summary>
        public static bool Due { get; set; }

        /// <summary>Whether a stage is being audited now.</summary>
        public static bool Active => Auditing != null;

        /// <summary>
        /// Starts auditing <paramref name="stage"/> if one is due; pair it with <see cref="End"/>. Returns whether it started.
        /// </summary>
        public static bool Begin(string stage, MatterLedger ledger)
        {
            if (!Enabled || ledger == null || Auditing != null || (!Due && Time.realtimeSinceStartup < NextAudit))
            {
                return false;
            }

            Auditing = ledger;
            StageName = stage;
            Take(ledger, Before, Stock);
            Reacted.Clear();
            for (int reagent = 0; reagent < ledger.ReagentCount; reagent++)
            {
                Reacted.Add(0d);
            }

            return true;
        }

        /// <summary>Ends the stage <see cref="Begin"/> started and logs every reagent that drifted; returns how many did.</summary>
        public static int End()
        {
            MatterLedger ledger = Auditing;
            if (ledger == null)
            {
                return 0;
            }

            Auditing = null;
            NextAudit = Time.realtimeSinceStartup + IntervalSeconds;
            int drifted = 0;
            for (int reagent = 0; reagent < ledger.ReagentCount && reagent < Before.Count; reagent++)
            {
                double after = ledger.Census((ushort)reagent);
                double drift = after - Before[reagent] - Reacted[reagent];
                double tolerance = LeastDrift + DriftShare * Stock[reagent];
                if (drift > tolerance || drift < -tolerance)
                {
                    drifted++;
                    // Unity's log, not Serilog's: a scenario fails on it.
                    Debug.LogError($"[MatterAudit] {StageName} changed reagent {reagent}'s moles by {drift:G6} "
                        + $"outside the ledger (stock {Stock[reagent]:G6}): a write escaped SS3D0009/SS3D0011");
                }
            }

            return drifted;
        }

        /// <summary>
        /// Declares a mix's moles before (<paramref name="sign"/> −1) and after (+1) a conversion the ledger doesn't see yet
        /// (a container's recipe, until phase 6), while a stage is audited.
        /// </summary>
        public static void Declare(IReadOnlyList<MixtureEntry> mix, ReagentRegistry registry, int sign)
        {
            if (Auditing == null || mix == null || registry == null)
            {
                return;
            }

            for (int i = 0; i < mix.Count; i++)
            {
                MixtureEntry entry = mix[i];
                if (entry.Reagent < Reacted.Count && registry.TryGet(entry.Reagent, out ReagentDefinition definition))
                {
                    Reacted[entry.Reagent] += sign * (double)definition.VolumeMlToMoles(entry.VolumeMl);
                }
            }
        }

        /// <summary>
        /// A reservoir joining (<paramref name="sign"/> +1) or leaving (−1) the ledger while a stage is audited: what it holds
        /// enters or leaves the census without moving, so it is declared.
        /// </summary>
        public static void Joined(System.Func<ushort, float> available, int sign)
        {
            if (Auditing == null || available == null)
            {
                return;
            }

            for (int reagent = 0; reagent < Reacted.Count; reagent++)
            {
                Reacted[reagent] += sign * (double)available((ushort)reagent);
            }
        }

        private static void Take(MatterLedger ledger, List<double> census, List<double> stock)
        {
            census.Clear();
            stock.Clear();
            for (int reagent = 0; reagent < ledger.ReagentCount; reagent++)
            {
                census.Add(ledger.Census((ushort)reagent, out double held));
                stock.Add(held);
            }
        }
    }
}
