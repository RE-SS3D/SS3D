using System;
using System.Globalization;

namespace SS3D.Systems.Rounds
{
    /// <summary>
    /// Watchdog options for an unattended server (<c>2026-11_sandbox-server.md</c> Decision 13), from the
    /// command line: <c>-heartbeat-file=&lt;path&gt;</c> rewrites a Unix timestamp from the main thread every
    /// <see cref="HeartbeatSeconds"/>, so a container healthcheck can tell a stall from a busy server, and
    /// <c>-exit-after-rounds=&lt;N&gt;</c> quits with code 0 once the Nth round has reset, so the supervisor
    /// starts a fresh process. A crash still exits nonzero.
    /// </summary>
    public readonly struct ServerLifetimeOptions
    {
        public const string HeartbeatFlag = "-heartbeat-file=";
        public const string ExitAfterRoundsFlag = "-exit-after-rounds=";
        public const int HeartbeatSeconds = 5;
        /// <summary>Said in OOC chat, and shown on the round-end screen, during the round the server exits after.</summary>
        public const string RestartNotice = "The server restarts after this round.";

        /// <summary>Empty when no heartbeat was asked for.</summary>
        public string HeartbeatPath { get; }

        /// <summary>0 when the server never exits on its own.</summary>
        public int ExitAfterRounds { get; }

        public ServerLifetimeOptions(string heartbeatPath, int exitAfterRounds)
        {
            HeartbeatPath = heartbeatPath ?? string.Empty;
            ExitAfterRounds = Math.Max(0, exitAfterRounds);
        }

        public static ServerLifetimeOptions Parse(string[] args)
        {
            string heartbeat = string.Empty;
            int exitAfter = 0;
            foreach (string arg in args)
            {
                if (arg.StartsWith(HeartbeatFlag, StringComparison.OrdinalIgnoreCase))
                    heartbeat = arg.Substring(HeartbeatFlag.Length).Trim('"');
                else if (arg.StartsWith(ExitAfterRoundsFlag, StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(arg.AsSpan(ExitAfterRoundsFlag.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out int rounds))
                    exitAfter = rounds;
            }

            return new ServerLifetimeOptions(heartbeat, exitAfter);
        }

        /// <summary>True once <paramref name="roundsReset"/> reaches the limit.</summary>
        public bool ShouldExit(int roundsReset) => ExitAfterRounds > 0 && roundsReset >= ExitAfterRounds;

        /// <summary>
        /// A round is on, from its countdown to its end, and the server exits after it. With none on it never is, even once the limit
        /// is reached: a countdown that was cancelled and a start that failed have used up a number, and another round follows.
        /// </summary>
        public bool IsLastRound(int round, RoundState state) => state != RoundState.Stopped && ShouldExit(round);
    }
}
