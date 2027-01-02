using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Rounds
{
    /// <summary>What ended the round (<c>round-end.md</c> §2).</summary>
    public enum RoundEndTrigger
    {
        GamemodeCondition = 0,
        Timer = 1,
        Admin = 2,
        /// <summary>The emergency shuttle reached CentCom (<c>round-end.md</c> §3).</summary>
        Evacuation = 3,
    }

    /// <summary>Who won (<c>antagonist-content.md</c> §6). Extended, admin ends and timeouts without a rule are <see cref="None"/>.</summary>
    public enum RoundWinner
    {
        None = 0,
        Operatives = 1,
        OperativesMinor = 2,
        Crew = 3,
    }

    public enum ObjectiveResult
    {
        Failed = 0,
        Met = 1,
    }

    /// <summary>What an evacuation came to for one player (<c>round-end.md</c> §5); <see cref="None"/> after any other end.</summary>
    public enum EscapeFate : byte
    {
        None = 0,

        /// <summary>On the shuttle when it left, and alive aboard when it arrived.</summary>
        Escaped = 1,

        /// <summary>On the shuttle when it left, but dead or off it when it arrived.</summary>
        LostAboard = 2,

        /// <summary>Alive when the shuttle left without them.</summary>
        LeftBehind = 3,

        /// <summary>Dead already when the shuttle left.</summary>
        Died = 4,
    }

    /// <summary>One player who took a body this round, as they stood when the trigger fired.</summary>
    [Serializable]
    public struct RoundOutcomePlayer
    {
        public string Ckey;
        public string Name;
        public string Job;
        public bool Alive;
        /// <summary>Listed under the antagonist roster instead of the crew.</summary>
        public bool Antagonist;
        public EscapeFate Fate;
    }

    /// <summary>A team objective and its result, read when the round ended.</summary>
    [Serializable]
    public struct RoundOutcomeObjective
    {
        public string Text;
        public ObjectiveResult Result;
    }

    /// <summary>
    /// The round's ledger (<c>round-end.md</c> §2, §5), fixed on the server at the instant a trigger fires.
    /// Nothing in it is computed afterwards; the summary and the lobby's Last round tab only display it.
    /// </summary>
    [Serializable]
    public sealed class RoundOutcome
    {
        public int RoundId;
        public RoundEndTrigger Trigger;
        public RoundWinner Winner;
        /// <summary>The mode the admin configured ("Secret"), shown struck through when it differs from <see cref="Mode"/>.</summary>
        public string ConfiguredMode = "";
        /// <summary>The resolved mode, revealed at round end (<c>round-end.md</c> §4).</summary>
        public string Mode = "";
        public string Map = "";
        public string Reason = "";
        public bool StationDestroyed;
        public int DurationSeconds;
        /// <summary>Label of the antagonist roster ("Operatives"); empty when the round had none.</summary>
        public string AntagonistLabel = "";
        public RoundOutcomePlayer[] Players = Array.Empty<RoundOutcomePlayer>();
        public RoundOutcomeObjective[] Objectives = Array.Empty<RoundOutcomeObjective>();
        /// <summary>A line on what the crew got done besides, such as the mail it delivered; empty for none.</summary>
        public string CrewNote = "";
        /// <summary>The server exits after this round by its round limit; an admin's restart can still change, see <see cref="ServerRestartRules.ShowsOnSummary"/>.</summary>
        public bool ServerRestarts;
    }

    /// <summary>What the shuttle brought to CentCom, read at the instant it arrives.</summary>
    public interface IEvacuationResult
    {
        /// <summary>Everyone's fate, by ckey.</summary>
        IReadOnlyDictionary<string, EscapeFate> Fates { get; }

        /// <summary>Whether <paramref name="thing"/>, or whatever holds it, is aboard.</summary>
        bool IsAboard(Component thing);
    }

    /// <summary>What a trigger asks for; <see cref="RoundSubSystem.RequestRoundEnd"/> turns it into a <see cref="RoundOutcome"/>.</summary>
    public readonly struct RoundEndRequest
    {
        public readonly RoundEndTrigger Trigger;
        public readonly RoundWinner Winner;
        public readonly bool StationDestroyed;
        /// <summary>A gamemode's own wording; null uses <see cref="RoundOutcomeText.DefaultReason"/>.</summary>
        public readonly string Reason;
        /// <summary>Only for <see cref="RoundEndTrigger.Evacuation"/>.</summary>
        public readonly IEvacuationResult Evacuation;

        public RoundEndRequest(RoundEndTrigger trigger, RoundWinner winner = RoundWinner.None,
            bool stationDestroyed = false, string reason = null, IEvacuationResult evacuation = null)
        {
            Trigger = trigger;
            Winner = winner;
            StationDestroyed = stationDestroyed;
            Reason = reason;
            Evacuation = evacuation;
        }

        public static RoundEndRequest Timer => new(RoundEndTrigger.Timer);

        public static RoundEndRequest Admin => new(RoundEndTrigger.Admin);

        public static RoundEndRequest Evacuated(IEvacuationResult result) => new(RoundEndTrigger.Evacuation, evacuation: result);

        /// <summary>The same end with the gamemode's <paramref name="winner"/> and wording.</summary>
        public RoundEndRequest WonBy(RoundWinner winner, string reason) => new(Trigger, winner, StationDestroyed, reason, Evacuation);

        /// <summary>The device detonated: its countdown ran out (<c>Nuke.Detonate</c>).</summary>
        public static RoundEndRequest Detonation =>
            new(RoundEndTrigger.GamemodeCondition, RoundWinner.Operatives, true, "The nuclear device detonated.");
    }

    /// <summary>Player-facing wording for an outcome, shared by the overlay, the banner and the lobby tab.</summary>
    public static class RoundOutcomeText
    {
        public static string DefaultReason(RoundEndTrigger trigger) => trigger switch
        {
            RoundEndTrigger.Timer => "Time ran out.",
            RoundEndTrigger.Admin => "Ended by an admin.",
            RoundEndTrigger.Evacuation => "The emergency shuttle reached CentCom.",
            _ => "The round's end condition was met.",
        };

        public static string Title(RoundWinner winner) => winner switch
        {
            RoundWinner.Operatives => "Operatives win",
            RoundWinner.OperativesMinor => "Minor operative win",
            RoundWinner.Crew => "Crew win",
            _ => "No winner",
        };

        /// <summary>m:ss under an hour, else h:mm:ss.</summary>
        public static string Duration(int seconds)
        {
            seconds = Math.Max(0, seconds);
            TimeSpan time = TimeSpan.FromSeconds(seconds);
            return time.TotalHours >= 1
                ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}"
                : $"{time.Minutes:00}:{time.Seconds:00}";
        }

        /// <summary>Alive out of the roster: "3 / 5".</summary>
        public static string AliveCount(int alive, int total) => $"{alive} / {total}";

        /// <summary>"3 / 5 escaped".</summary>
        public static string EscapedCount(int escaped, int total) => $"{escaped} / {total} escaped";

        /// <summary>A roster row's status and the viewer's own fate; without an evacuation, whether they lived.</summary>
        public static string Fate(EscapeFate fate, bool alive) => fate switch
        {
            EscapeFate.Escaped => "Escaped",
            EscapeFate.LostAboard => "Lost aboard",
            EscapeFate.LeftBehind => "Left behind",
            EscapeFate.Died => "Died",
            _ => alive ? "Alive" : "Dead",
        };
    }
}
