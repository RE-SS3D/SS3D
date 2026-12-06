using System;
using System.Collections.Generic;

namespace SS3D.UI.Lobby
{
    /// <summary>What a player's row says they are doing: the lobby's Players tab (UI bible, "Players").</summary>
    public enum LobbyPlayerStatus
    {
        NotReady = 0,
        Ready = 1,
        /// <summary>Watching as a ghost before the round starts.</summary>
        Observing = 2,
        /// <summary>Connected, but the client hasn't reported its first round trip yet.</summary>
        Loading = 4,
        /// <summary>Has a body in the round. Never says which job: the list is of accounts, not characters.</summary>
        InRound = 5,
        Ghost = 6,
        /// <summary>The round runs and this player hasn't joined it.</summary>
        InLobby = 7,
        /// <summary>
        /// The round runs and the viewer can't see ghosts: the row shows no status, because a body turning into a ghost
        /// would tell the living who has died (observer.md §1).
        /// </summary>
        Hidden = 8,
    }

    /// <summary>How good a round trip is: three bars lit by it.</summary>
    public enum LobbyPingTier
    {
        /// <summary>Not reported yet: no bar is lit.</summary>
        Unknown = 0,
        Good = 1,
        Fair = 2,
        Poor = 3,
    }

    /// <summary>One online account as the host reads it from replicated state, before any wording.</summary>
    public struct LobbyPlayerEntry
    {
        /// <summary>The account's name (its ckey), never the character's.</summary>
        public string Name;
        public bool IsYou;
        /// <summary>Runs the server (a listen server's own client); nobody does on a dedicated server.</summary>
        public bool IsHost;
        public bool IsAdmin;
        /// <summary>The round trip in ms as the client last reported it; negative until it has.</summary>
        public int PingMs;
        public bool Ready;
        /// <summary>Has a body or a ghost this round.</summary>
        public bool HasEntity;
        public bool IsGhost;
    }

    /// <summary>A status as the row shows it: the word, its colour key and its glyph.</summary>
    public readonly struct LobbyPlayerState
    {
        public readonly LobbyPlayerStatus Status;
        /// <summary>The suffix of <c>lobby-players__state--</c> (Lobby's LobbyPlayers.uss colours it).</summary>
        public readonly string Key;
        public readonly string Label;
        /// <summary>The <c>lobby__icon--</c> modifier.</summary>
        public readonly string Icon;

        public LobbyPlayerState(LobbyPlayerStatus status, string key, string label, string icon)
        {
            Status = status;
            Key = key;
            Label = label;
            Icon = icon;
        }
    }

    /// <summary>A connection's ping as the row and the stats show it.</summary>
    public readonly struct LobbyPing
    {
        public readonly int Ms;
        public readonly LobbyPingTier Tier;
        /// <summary>How many of the three bars are lit.</summary>
        public readonly int Lit;
        /// <summary>The host's own connection never leaves the machine: it reads "local", with no bars.</summary>
        public readonly bool Local;
        /// <summary>A connection bad enough that its owner may lag; the row says so in its tooltip.</summary>
        public readonly bool Slow;
        public readonly string Label;

        public LobbyPing(int ms, LobbyPingTier tier, int lit, bool local, bool slow, string label)
        {
            Ms = ms;
            Tier = tier;
            Lit = lit;
            Local = local;
            Slow = slow;
            Label = label;
        }
    }

    /// <summary>One row of the Players tab.</summary>
    public readonly struct LobbyPlayerRow
    {
        public readonly string Name;
        public readonly bool IsYou;
        public readonly bool IsHost;
        public readonly bool IsAdmin;
        public readonly LobbyPlayerState State;
        public readonly LobbyPing Ping;

        public LobbyPlayerRow(string name, bool isYou, bool isHost, bool isAdmin, LobbyPlayerState state, LobbyPing ping)
        {
            Name = name;
            IsYou = isYou;
            IsHost = isHost;
            IsAdmin = isAdmin;
            State = state;
            Ping = ping;
        }
    }

    /// <summary>Everything the Players tab shows: the stats row and the rows under it.</summary>
    public sealed class LobbyPlayersSnapshot
    {
        /// <summary>"14 / 40", or just the count when the server states no cap.</summary>
        public string CountText { get; }
        /// <summary>The host's name; a dash when nobody hosts (a dedicated server).</summary>
        public string HostName { get; }
        public bool HasHost { get; }
        /// <summary>The viewer's own connection (the stats row's "Your ping").</summary>
        public LobbyPing YourPing { get; }
        public IReadOnlyList<LobbyPlayerRow> Rows { get; }

        public LobbyPlayersSnapshot(string countText, string hostName, bool hasHost, LobbyPing yourPing,
            IReadOnlyList<LobbyPlayerRow> rows)
        {
            CountText = countText;
            HostName = hostName;
            HasHost = hasHost;
            YourPing = yourPing;
            Rows = rows;
        }
    }

    /// <summary>
    /// The Players tab's rules, pure so they can be tested: a row's status, a ping's tier and bars, and the rows' order.
    /// One row per account, never per character: in a round the list says who is playing and not as whom, so it gives
    /// no job away (UI bible, "Players").
    /// </summary>
    public static class LobbyPlayersModel
    {
        /// <summary>Under this many ms a round trip is good: all three bars.</summary>
        public const int GoodBelowMs = 70;

        /// <summary>Under this many ms a round trip is fair (two bars); from it on it is poor (one).</summary>
        public const int FairBelowMs = 130;

        /// <summary>From this many ms a connection is slow enough to warn that its owner may lag.</summary>
        public const int SlowFromMs = 150;

        /// <summary>What the Host cell reads when nobody hosts (a dedicated server).</summary>
        private const string NoHost = "—";

        /// <summary>
        /// Where a player is. A client that hasn't reported its round trip is still loading; then, in a round, a ghost,
        /// a body or still in the lobby; before one, observing, ready or not. In a round only a viewer who
        /// <paramref name="seesGhosts"/> gets a status: on a living client a ghost is never spawned, so the dead would
        /// read as back in the lobby and give the death away.
        /// </summary>
        public static LobbyPlayerState State(in LobbyPlayerEntry player, bool inRound, bool seesGhosts)
        {
            if (player.PingMs < 0 && !player.IsHost)
                return new LobbyPlayerState(LobbyPlayerStatus.Loading, "loading", "Loading", "refresh");
            if (inRound)
            {
                if (!seesGhosts) return new LobbyPlayerState(LobbyPlayerStatus.Hidden, "hidden", string.Empty, string.Empty);
                if (player.IsGhost) return new LobbyPlayerState(LobbyPlayerStatus.Ghost, "ghost", "Ghost", "ghost");
                return player.HasEntity
                    ? new LobbyPlayerState(LobbyPlayerStatus.InRound, "round", "In round", "user")
                    : new LobbyPlayerState(LobbyPlayerStatus.InLobby, "lobby", "In lobby", "clock");
            }

            if (player.IsGhost) return new LobbyPlayerState(LobbyPlayerStatus.Observing, "observing", "Observing", "eye");
            return player.Ready
                ? new LobbyPlayerState(LobbyPlayerStatus.Ready, "ready", "Ready", "check")
                : new LobbyPlayerState(LobbyPlayerStatus.NotReady, "notready", "Not ready", "clock");
        }

        /// <summary>A round trip in ms as bars and words: under 70 ms all three bars, under 130 two, otherwise one.</summary>
        public static LobbyPing Ping(int ms, bool local = false)
        {
            if (local) return new LobbyPing(0, LobbyPingTier.Good, 0, true, false, "local");
            if (ms < 0) return new LobbyPing(-1, LobbyPingTier.Unknown, 0, false, false, "—");
            if (ms < GoodBelowMs) return new LobbyPing(ms, LobbyPingTier.Good, 3, false, false, ms + " ms");
            if (ms < FairBelowMs) return new LobbyPing(ms, LobbyPingTier.Fair, 2, false, false, ms + " ms");
            return new LobbyPing(ms, LobbyPingTier.Poor, 1, false, ms >= SlowFromMs, ms + " ms");
        }

        /// <summary>
        /// The tab's snapshot from the online accounts: the host first, then everyone by name, so a row stays where it
        /// is while pings move. <paramref name="cap"/> is the server's player cap (0 when it isn't known).
        /// <paramref name="seesGhosts"/> is true when the viewer's client holds every ghost: it hosts, or is a ghost itself.
        /// </summary>
        public static LobbyPlayersSnapshot Build(IEnumerable<LobbyPlayerEntry> players, bool inRound, bool seesGhosts, int cap)
        {
            List<LobbyPlayerEntry> sorted = new(players);
            sorted.Sort(CompareRows);
            List<LobbyPlayerRow> rows = new(sorted.Count);
            string hostName = NoHost;
            bool hasHost = false;
            LobbyPing yourPing = Ping(-1);
            foreach (LobbyPlayerEntry player in sorted)
            {
                string name = string.IsNullOrEmpty(player.Name) ? "?" : player.Name;
                LobbyPing ping = Ping(player.PingMs, player.IsHost);
                rows.Add(new LobbyPlayerRow(name, player.IsYou, player.IsHost, player.IsAdmin, State(player, inRound, seesGhosts), ping));
                if (player.IsHost && !hasHost)
                {
                    hasHost = true;
                    hostName = name;
                }

                if (player.IsYou) yourPing = ping;
            }

            string count = cap > 0 ? $"{rows.Count} / {cap}" : rows.Count.ToString();
            return new LobbyPlayersSnapshot(count, hostName, hasHost, yourPing, rows);
        }

        private static int CompareRows(LobbyPlayerEntry a, LobbyPlayerEntry b)
        {
            if (a.IsHost != b.IsHost) return a.IsHost ? -1 : 1;
            int byName = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            return byName != 0 ? byName : string.CompareOrdinal(a.Name, b.Name);
        }
    }
}
