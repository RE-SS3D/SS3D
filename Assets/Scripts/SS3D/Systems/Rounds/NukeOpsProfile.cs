using System;
using System.Linq;

namespace SS3D.Systems.Rounds
{
    /// <summary>
    /// The 24/7 Nuke Ops server profile (test-server.md T8; effort <c>2026-11_round-end-loop</c> P4): a server
    /// launched with <see cref="CommandLineFlag"/> runs Secret rounds on its own, 30 minutes each. Its countdown waits
    /// for <see cref="MinimumReadyPlayers"/> connected players, and it only draws a squad once that many are ready. Unlike <see cref="SandboxProfile"/>
    /// it keeps the normal server rules: no open build, no respawn, map persistence on, players ready
    /// themselves. Like it, the flag only overlays the in-memory <see cref="ServerSettings"/> at boot and
    /// never writes saved settings.
    /// </summary>
    public static class NukeOpsProfile
    {
        public const string CommandLineFlag = "-nukeops";

        public const int RoundLengthMinutes = 30;
        /// <summary>Also the <see cref="ServerSettings.Default"/> threshold: Secret below this many ready players runs Extended.</summary>
        public const int MinimumReadyPlayers = 4;

        /// <summary>Overrides <see cref="RoundLengthMinutes"/>, for tests: <c>-nukeops-round-minutes=1</c>.</summary>
        public const string RoundMinutesFlag = "-nukeops-round-minutes=";
        /// <summary>
        /// Overrides <see cref="MinimumReadyPlayers"/>, for tests: <c>-nukeops-min-ready=1</c>. It sets both the connected
        /// count the countdown waits for and the ready count a squad needs, unless <see cref="MinimumConnectedFlag"/> is given.
        /// </summary>
        public const string MinimumReadyFlag = "-nukeops-min-ready=";
        /// <summary>
        /// Connected players the countdown waits for, apart from the squad threshold: <c>-nukeops-min-connected=1</c>
        /// starts rounds with anyone online, and a round with fewer than the ready threshold runs Extended.
        /// </summary>
        public const string MinimumConnectedFlag = "-nukeops-min-connected=";
        /// <summary>Overrides the 120 s lobby countdown, for tests: <c>-nukeops-countdown-seconds=20</c>.</summary>
        public const string CountdownSecondsFlag = "-nukeops-countdown-seconds=";

        /// <summary>Seconds from arming the nuclear device to detonation (antagonist-content.md §6 leaves it open).</summary>
        public const int NukeCountdownSeconds = 180;
        /// <summary>
        /// Overrides <see cref="NukeCountdownSeconds"/> on any server, profile or not: <c>-nukeops-nuke-seconds=90</c>.
        /// A short countdown suits a tiny station where the crew can be gone by the time the device is armed.
        /// </summary>
        public const string NukeSecondsFlag = "-nukeops-nuke-seconds=";

        public static bool RequestedOnCommandLine =>
            Environment.GetCommandLineArgs().Any(arg => string.Equals(arg, CommandLineFlag, StringComparison.OrdinalIgnoreCase));

        public static string MotdFor(int minimumReady) =>
            "Nuke Ops server: rounds start on their own and last 30 minutes. "
            + $"With {minimumReady} or more ready players, a squad of Nuclear Operatives is sent to blow up the station; "
            + "fewer runs a quiet round. Everyone is in the operative draw unless they opt out in the Jobs tab. "
            + "Report bugs with F8.";

        /// <summary>The round length from <see cref="RoundMinutesFlag"/>, else <see cref="RoundLengthMinutes"/>.</summary>
        public static int RoundMinutesFrom(string[] args) =>
            IntFlag(args, RoundMinutesFlag, 1, 1440) ?? RoundLengthMinutes;

        /// <summary>The ready-player threshold from <see cref="MinimumReadyFlag"/>, else <see cref="MinimumReadyPlayers"/>.</summary>
        public static int MinimumReadyFrom(string[] args) =>
            IntFlag(args, MinimumReadyFlag, 1, 256) ?? MinimumReadyPlayers;

        /// <summary>The connected count from <see cref="MinimumConnectedFlag"/>, else <paramref name="minimumReady"/>.</summary>
        public static int MinimumConnectedFrom(string[] args, int minimumReady) =>
            IntFlag(args, MinimumConnectedFlag, 1, 256) ?? minimumReady;

        /// <summary>The lobby countdown from <see cref="CountdownSecondsFlag"/>, else <see cref="ServerSettings.DefaultCountdownSeconds"/>.</summary>
        public static int CountdownSecondsFrom(string[] args) =>
            IntFlag(args, CountdownSecondsFlag, 5, 3600) ?? ServerSettings.DefaultCountdownSeconds;

        /// <summary>The device countdown from <see cref="NukeSecondsFlag"/>, else <see cref="NukeCountdownSeconds"/>.</summary>
        public static int NukeSecondsFrom(string[] args) =>
            IntFlag(args, NukeSecondsFlag, 10, 3600) ?? NukeCountdownSeconds;

        /// <summary>The Nuke Ops rules over <paramref name="settings"/>; map and server name are kept.</summary>
        public static ServerSettings Apply(ServerSettings settings)
        {
            string[] args = Environment.GetCommandLineArgs();
            int minimumReady = MinimumReadyFrom(args);
            return Apply(settings, RoundMinutesFrom(args), minimumReady, CountdownSecondsFrom(args),
                MinimumConnectedFrom(args, minimumReady));
        }

        /// <param name="minimumConnected">Connected players to count down; 0 means <paramref name="minimumReady"/>.</param>
        public static ServerSettings Apply(ServerSettings settings, int roundLengthMinutes, int minimumReady,
            int countdownSeconds = ServerSettings.DefaultCountdownSeconds, int minimumConnected = 0)
        {
            settings.Mode = "Secret";
            settings.RoundLengthMinutes = roundLengthMinutes;
            settings.MinimumReadyForNukeOps = minimumReady;
            settings.MinimumConnected = minimumConnected > 0 ? minimumConnected : minimumReady;
            settings.CountdownSeconds = countdownSeconds;
            settings.AllowLateJoin = true;
            settings.AutoStart = true;
            settings.AllConnectedReady = false;
            settings.RespawnEnabled = false;
            settings.RemoveCorpseOnRespawn = false;
            settings.MapPersistence = true;
            settings.AntagonistOptInDefault = true;
            settings.Motd = MotdFor(minimumReady);
            return settings;
        }

        private static int? IntFlag(string[] args, string prefix, int min, int max)
        {
            foreach (string arg in args)
            {
                if (arg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(arg.AsSpan(prefix.Length), out int value) && value >= min && value <= max)
                    return value;
            }

            return null;
        }
    }
}
