using System;

namespace SS3D.Systems.Rounds
{
    [Serializable]
    public struct ServerSettings
    {
        // Empty means no preference yet; the server selects an available saved template.
        public string Map;
        public string Mode;
        public int PlayerCap;
        public int RoundLengthMinutes;
        public bool AllowLateJoin;
        /// <summary>
        /// Connected players needed before the auto-start countdown runs (lobby.md §7, lobby effort Decision 8). Ready
        /// only decides who spawns.
        /// </summary>
        public int MinimumConnected;
        /// <summary>Length of the auto-start countdown, in seconds (<see cref="DefaultCountdownSeconds"/>).</summary>
        public int CountdownSeconds;
        /// <summary>Nuclear Operative opt-ins a Nuke Ops round needs among ready players, 1–5; fewer runs Extended (Decision 10).</summary>
        public int MinimumOperatives;
        /// <summary>
        /// The emergency shuttle is called on its own once at most this share of the crew is alive, in percent; 0 is off
        /// (round-config.md §2).
        /// </summary>
        public int AutoEvacuationPercent;
        public string ServerName;
        public string Motd;

        // Server rules with no admin form field yet; the sandbox and Nuke Ops profiles set them at boot
        // (SandboxProfile, NukeOpsProfile). A whole-form admin save keeps the current values.
        /// <summary>
        /// Starts a countdown on its own while Stopped once <see cref="MinimumConnected"/> players are connected
        /// (lobby.md §7). On by default for a dedicated server (<see cref="ForDedicatedServer"/>).
        /// </summary>
        public bool AutoStart;
        /// <summary>At round start, every connected player who isn't observing counts as ready.</summary>
        public bool AllConnectedReady;
        /// <summary>Ghosts may respawn as a fresh body after <see cref="RespawnCooldownSeconds"/>.</summary>
        public bool RespawnEnabled;
        /// <summary>Despawn the player's previous corpse after a successful respawn.</summary>
        public bool RemoveCorpseOnRespawn;
        /// <summary>Seconds from death until respawn is allowed.</summary>
        public int RespawnCooldownSeconds;
        /// <summary>Map editor save, export, load, delete, new map and the round-end autosave.</summary>
        public bool MapPersistence;
        /// <summary>
        /// Ready players Secret needs before it runs Nuke Ops; fewer runs Extended (round-end loop Decision 23).
        /// An explicit Nuclear Emergency skips the check. The <c>-nukeops</c> profile sets it (<see cref="NukeOpsProfile"/>).
        /// </summary>
        public int MinimumReadyForNukeOps;
        /// <summary>
        /// Antagonist categories a character never set count as opted in. Off by default (lobby.md §4); the
        /// <c>-nukeops</c> profile turns it on for Playtest 1 so a squad draw finds operatives (lobby effort deviation).
        /// </summary>
        public bool AntagonistOptInDefault;
        /// <summary>
        /// Global OOC is muted (round-config.md §2): a server rule an admin flips in any round state. LOOC, dead chat
        /// and admin chat are unaffected. Saved with the server info, so it outlasts a restart.
        /// </summary>
        public bool OocMuted;
        /// <summary>
        /// A language model plays the station AI, from the next round on (station-ai effort). Off by default: it costs
        /// money and sends radio chat to an outside service, which the lobby then tells players. The key for the service
        /// is a file on the server and never part of these settings.
        /// </summary>
        public bool StationAi;
        /// <summary>What the model may cost in one round, in US cents; past it the AI goes offline until the next round.</summary>
        public int StationAiCapCents;
        /// <summary>
        /// The station events (round-config.md §2): a server rule too, applied at once in any round state and saved with
        /// the server info.
        /// </summary>
        public EventDirectorSettings EventDirector;

        public const int DefaultCountdownSeconds = 120;
        public const int DefaultAutoEvacuationPercent = 20;
        public const int DefaultStationAiCapCents = 50;
        public const int MaxStationAiCapCents = 10000;

        public static ServerSettings Default => new()
        {
            Map = "", Mode = "Secret", PlayerCap = 32, RoundLengthMinutes = 30, AllowLateJoin = true, MinimumConnected = 1,
            CountdownSeconds = DefaultCountdownSeconds, MinimumOperatives = 1, AutoEvacuationPercent = DefaultAutoEvacuationPercent,
            ServerName = ServerInfoText.DefaultName, Motd = ServerInfoText.DefaultMotd,
            RespawnCooldownSeconds = 30, MapPersistence = true, MinimumReadyForNukeOps = NukeOpsProfile.MinimumReadyPlayers,
            StationAiCapCents = DefaultStationAiCapCents,
            EventDirector = EventDirectorSettings.Default,
        };

        /// <summary>A dedicated server runs rounds on its own (round-end.md §6, Q16); a listen host starts them by hand.</summary>
        public static ServerSettings ForDedicatedServer(ServerSettings settings)
        {
            settings.AutoStart = true;
            return settings;
        }

        public bool IsValid => PlayerCap is >= 1 and <= 256
            && MinimumConnected is >= 1 and <= 256
            && CountdownSeconds is >= 5 and <= 3600
            && MinimumOperatives is >= 1 and <= Roles.SquadDraw.MaxSize
            && AutoEvacuationPercent is >= 0 and <= 100
            && RoundLengthMinutes is >= 1 and <= 1440
            && RespawnCooldownSeconds is >= 0 and <= 3600
            && MinimumReadyForNukeOps is >= 1 and <= 256;

        /// <summary>These form values with the name, MOTD and server rules of <paramref name="current"/>, which the admin form does not edit.</summary>
        public ServerSettings WithRulesOf(ServerSettings current)
        {
            ServerSettings result = this;
            result.ServerName = current.ServerName;
            result.Motd = current.Motd;
            result.AutoStart = current.AutoStart;
            result.AllConnectedReady = current.AllConnectedReady;
            result.RespawnEnabled = current.RespawnEnabled;
            result.RemoveCorpseOnRespawn = current.RemoveCorpseOnRespawn;
            result.RespawnCooldownSeconds = current.RespawnCooldownSeconds;
            result.MapPersistence = current.MapPersistence;
            result.MinimumReadyForNukeOps = current.MinimumReadyForNukeOps;
            result.AntagonistOptInDefault = current.AntagonistOptInDefault;
            result.OocMuted = current.OocMuted;
            result.EventDirector = current.EventDirector;
            return result.WithStationAiOf(current);
        }

        /// <summary>These settings with the station AI's of <paramref name="other"/>, cleaned up: an unusable value becomes the default.</summary>
        public ServerSettings WithStationAiOf(ServerSettings other)
        {
            ServerSettings result = this;
            result.StationAi = other.StationAi;
            result.StationAiCapCents = other.StationAiCapCents <= 0
                ? DefaultStationAiCapCents : Math.Min(other.StationAiCapCents, MaxStationAiCapCents);
            return result;
        }
    }

    /// <summary><see cref="Unplayable"/>: the map loaded but fails the round-start check (creative-mode §8).</summary>
    public enum StationLoadState { NotLoaded, Loading, Initializing, Ready, Failed, Unplayable }

    /// <summary><see cref="EventOn"/> and <see cref="EventOff"/> carry the one event's id in <see cref="EventDirectorSettings.Disabled"/>.</summary>
    public enum ServerSetting { Map, Mode, PlayerCap, RoundLengthMinutes, AllowLateJoin, ServerName, Motd, MinimumConnected, AutoStart, MinimumOperatives, CountdownSeconds, OocMuted, AutoEvacuationPercent, EventDirectorMode, EventStoryteller, EventFrequency, EventLargestSize, EventOn, EventOff, StationAi, StationAiCapCents }

    /// <summary>
    /// <see cref="EditMapAnyway"/> starts a round on a map that failed the round-start check, so it can be fixed in the
    /// Map Editor: Extended, and bodies without a spawn marker start on the nearest deck. <see cref="ForceEnd"/>
    /// ends an ongoing round and skips the summary beat, or skips the rest of the beat (held or not) when the round is
    /// already ending, so the lobby returns at once. Append new values: the enum crosses the wire as its number.
    /// </summary>
    public enum RoundAdminAction { Start, ForceStart, ExtendTimer, CancelCountdown, Stop, HoldEnd, ResumeEnd, EditMapAnyway, ForceEnd }
}
