using System;
using System.Collections.Generic;
using System.Linq;

namespace SS3D.Systems.Rounds
{
    /// <summary>
    /// One <see cref="RoundOutcome"/> as a particular viewer sees it: their own row highlighted and their
    /// fate spelled out (<c>round-end.md</c> §5). Pure, so EditMode tests cover it without UI.
    /// </summary>
    public sealed class RoundSummaryModel
    {
        /// <summary><see cref="LeftBehind"/> is alive when the shuttle left, but not aboard: neither good nor the end.</summary>
        public enum FateKind { Alive, Dead, NotPlayed, LeftBehind }

        public readonly struct Row
        {
            public readonly string Name;
            public readonly string Job;
            public readonly bool Alive;
            public readonly bool IsViewer;
            public readonly EscapeFate Fate;
            public FateKind Kind => KindOf(Fate, Alive);
            /// <summary>"Alive" or "Dead", or what an evacuation came to for them.</summary>
            public string Status => RoundOutcomeText.Fate(Fate, Alive);

            public Row(string name, string job, bool alive, bool isViewer, EscapeFate fate = EscapeFate.None)
            {
                Fate = fate;
                Name = name;
                Job = job;
                Alive = alive;
                IsViewer = isViewer;
            }
        }

        public RoundOutcome Outcome { get; }
        public string Title { get; }
        public FateKind Fate { get; }
        /// <summary>"Alive", "Dead", what an evacuation came to for them, or "Not played".</summary>
        public string FateText { get; }
        /// <summary>"Ada Vance, Chief Engineer"; or "In the lobby this round".</summary>
        public string FateWho { get; }
        /// <summary>The same in a word or two, for the in-round panel: "Ghost" when dead, else the job.</summary>
        public string FateNote { get; }
        public IReadOnlyList<Row> Antagonists { get; }
        public IReadOnlyList<Row> Crew { get; }
        public bool HasAntagonists => Antagonists.Count > 0;
        /// <summary>"CREW" next to an antagonist roster, "EVERYONE" without one.</summary>
        public string CrewLabel => HasAntagonists ? "CREW" : "EVERYONE";
        public string CrewCount => Count(Crew);
        public string AntagonistCount => Count(Antagonists);
        /// <summary>The configured mode differs from the revealed one (Secret → Nuclear Emergency).</summary>
        public bool ShowConfiguredMode =>
            !string.IsNullOrEmpty(Outcome.ConfiguredMode) && !string.Equals(Outcome.ConfiguredMode, Outcome.Mode, StringComparison.Ordinal);

        /// <summary>How many made it: off the station when the shuttle ended the round, else alive.</summary>
        private string Count(IReadOnlyList<Row> rows) => Outcome.Trigger == RoundEndTrigger.Evacuation
            ? RoundOutcomeText.EscapedCount(rows.Count(r => r.Fate == EscapeFate.Escaped), rows.Count)
            : RoundOutcomeText.AliveCount(rows.Count(r => r.Alive), rows.Count);

        private static FateKind KindOf(EscapeFate fate, bool alive) => fate switch
        {
            EscapeFate.Escaped => FateKind.Alive,
            EscapeFate.LostAboard or EscapeFate.Died => FateKind.Dead,
            EscapeFate.LeftBehind => FateKind.LeftBehind,
            _ => alive ? FateKind.Alive : FateKind.Dead,
        };

        public RoundSummaryModel(RoundOutcome outcome, string viewerCkey)
        {
            Outcome = outcome ?? throw new ArgumentNullException(nameof(outcome));
            Title = RoundOutcomeText.Title(outcome.Winner);
            RoundOutcomePlayer[] players = outcome.Players ?? Array.Empty<RoundOutcomePlayer>();
            bool IsViewer(RoundOutcomePlayer p) =>
                !string.IsNullOrEmpty(viewerCkey) && string.Equals(p.Ckey, viewerCkey, StringComparison.Ordinal);

            Antagonists = players.Where(p => p.Antagonist).Select(p => new Row(p.Name, p.Job, p.Alive, IsViewer(p), p.Fate)).ToArray();
            Crew = players.Where(p => !p.Antagonist).Select(p => new Row(p.Name, p.Job, p.Alive, IsViewer(p), p.Fate)).ToArray();

            RoundOutcomePlayer? viewer = players.Where(IsViewer).Select(p => (RoundOutcomePlayer?)p).FirstOrDefault();
            if (viewer == null)
            {
                Fate = FateKind.NotPlayed;
                FateText = "Not played";
                FateWho = FateNote = "In the lobby this round";
                return;
            }

            RoundOutcomePlayer me = viewer.Value;
            Fate = KindOf(me.Fate, me.Alive);
            FateText = RoundOutcomeText.Fate(me.Fate, me.Alive);
            FateWho = $"{me.Name}, {me.Job}";
            FateNote = me.Alive ? me.Job : "Ghost";
        }

        /// <summary>
        /// "Lobby in 0:24", or the hold notice; <paramref name="shortForm"/> is the summary's own, beside its clock
        /// or pause icon: "Lobby 0:24" / "Held".
        /// </summary>
        public static string Countdown(int secondsLeft, bool held, bool shortForm)
        {
            if (held)
                return shortForm ? "Held" : "Held by an admin";

            string time = $"{Math.Max(0, secondsLeft) / 60}:{Math.Max(0, secondsLeft) % 60:00}";
            return shortForm ? $"Lobby {time}" : $"Lobby in {time}";
        }

        /// <summary>Progress bar fill, 0–1; full while held.</summary>
        public static float Progress(int secondsLeft, bool held) =>
            held ? 1f : Math.Clamp(secondsLeft / (float)RoundEndBeat.Seconds, 0f, 1f);
    }
}
