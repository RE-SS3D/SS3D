using System;
using System.Linq;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using Coimbra;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Management;
using SS3D.Data.Persistence;
using SS3D.Logging;
using SS3D.Networking;
using SS3D.Networking.Settings;
using SS3D.Permissions;
using SS3D.Systems.Comms;
using SS3D.Systems.Persistence;
using SS3D.Systems.PlayerControl;
using SS3D.Systems.Tile.MapEditor;
using UnityEngine;

namespace SS3D.Systems.Rounds
{
    /// <summary>
    /// The server's configuration (tech-debt P6.5): the authoritative <see cref="ServerSettings"/>, the boot profiles
    /// (<c>-sandbox</c>, <c>-nukeops</c>), the saved name and MOTD, the public lobby metadata, and the admin
    /// Server Settings RPCs. <see cref="RoundSubSystem"/> reads <see cref="Current"/> and owns the round state.
    /// An admin asks once (<see cref="CmdReadServerSettings"/>); after that the server pushes every change to every
    /// admin (P6.6), including saved maps that appear on disk.
    /// </summary>
    public sealed partial class ServerSettingsService : NetworkSubSystem
    {
        /// <summary>How often the server looks for a changed saved-map list while an admin is online.</summary>
        private const float MapScanSeconds = 2f;

        private ServerSettings _settings = ServerSettings.Default;
        private string _statusNotice = "";
        /// <summary>Server: the <see cref="MapFlag"/> station, until the first default pick uses it.</summary>
        private string _bootMap;
        private bool _pushPending;
        private float _nextMapScan;
        private MapListing[] _pushedMaps = Array.Empty<MapListing>();

        // Public lobby metadata. Name/MOTD persist under ServerMeta; the rest describe this server process.
        // Only the public join policy is replicated; admin configuration stays behind a TargetRpc.
        private readonly SyncVar<bool> _allowLateJoin = new(true);
        private readonly SyncVar<string> _serverName = new(ServerInfoText.DefaultName);
        private readonly SyncVar<string> _motd = new(ServerInfoText.DefaultMotd);
        private readonly SyncVar<string> _publicMode = new(ServerSettings.Default.Mode);
        private readonly SyncVar<string> _serverBuild = new("");
        private readonly SyncVar<long> _serverStartedUnix = new();
        private readonly SyncVar<bool> _antagonistOptInDefault = new();
        private readonly SyncVar<string> _chatService = new("");
        private readonly SyncVar<int> _publicPlayerCap = new(ServerSettings.Default.PlayerCap);
        private readonly SyncVar<int> _publicMinimumConnected = new(ServerSettings.Default.MinimumConnected);
        private readonly SyncVar<string> _publicStoryteller = new("");

        /// <summary>
        /// Server: an admin save replaced the round configuration (previous, current). Name/MOTD and auto start
        /// edits don't raise it.
        /// </summary>
        public event Action<ServerSettings, ServerSettings> ServerChanged;

        /// <summary>Server: an admin set the auto start rule (on or off, even to its current value).</summary>
        public event Action ServerAutoStartSet;

        /// <summary>Server: the authoritative settings.</summary>
        public ServerSettings Current => _settings;
        public int PlayerCap => _settings.PlayerCap;

        /// <summary>Public: the player cap, for the lobby header's player count.</summary>
        public int PublicPlayerCap => _publicPlayerCap.Value;

        /// <summary>Public: connected players the lobby countdown waits for (<see cref="ServerSettings.MinimumConnected"/>).</summary>
        public int PublicMinimumConnected => _publicMinimumConnected.Value;

        public bool AllowLateJoin => _allowLateJoin.Value;
        public string ServerName => _serverName.Value;
        public string Motd => _motd.Value;
        /// <summary>The configured mode (Secret stays secret: it only resolves at round start).</summary>
        public string PublicMode => _publicMode.Value;
        /// <summary>The station events' storyteller; empty while no events can happen (<see cref="EventDirectorSettings.PublicStoryteller"/>).</summary>
        public string PublicStoryteller => _publicStoryteller.Value;
        public string ServerBuild => _serverBuild.Value;
        /// <summary>Public: whether an antagonist category a character never set counts as opted in (<see cref="ServerSettings.AntagonistOptInDefault"/>).</summary>
        public bool AntagonistOptInDefault => _antagonistOptInDefault.Value;
        /// <summary>Public: the outside service that radio chat goes to on this server, or empty. The lobby tells players before they join.</summary>
        public string ChatService => _chatService.Value;
        public DateTimeOffset ServerStarted => DateTimeOffset.FromUnixTimeSeconds(_serverStartedUnix.Value);

        public ServerSettings AdminSettings { get; private set; } = ServerSettings.Default;
        public MapListing[] AdminMaps { get; private set; } = Array.Empty<MapListing>();
        public string AdminSettingsStatus { get; private set; } = "Loading server settings…";
        /// <summary>Client: replies to this admin's settings actions so far (not periodic refreshes).</summary>
        public int AdminActionReplies { get; private set; }
        public bool HasAdminSettings { get; private set; }
        /// <summary>Client: counts admin snapshots received, so a view can tell it missed one.</summary>
        public int AdminSettingsVersion { get; private set; }

        /// <summary>Client: new admin settings arrived (an action reply or a push).</summary>
        public event Action AdminSettingsReceived;

        /// <summary>Picks the station a server plays until an admin picks another: <c>-map=firststation</c>.</summary>
        public const string MapFlag = "-map=";

        /// <summary>
        /// The map a server plays until an admin picks another: <paramref name="preferred"/> (<see cref="MapFlag"/>) when
        /// it is saved, else <paramref name="fallback"/> (the official map list's default), else the first one saved.
        /// </summary>
        public static string DefaultStation(string[] maps, string preferred = null, string fallback = null)
        {
            if (!string.IsNullOrEmpty(preferred))
            {
                string match = maps.FirstOrDefault(map => string.Equals(map, preferred, StringComparison.OrdinalIgnoreCase));
                if (match != null) return match;
            }

            string official = maps.FirstOrDefault(map => string.Equals(map, fallback, StringComparison.OrdinalIgnoreCase));
            return official ?? maps.FirstOrDefault() ?? "";
        }

        /// <summary>The station named by <see cref="MapFlag"/>, else null.</summary>
        public static string MapFrom(string[] args)
        {
            string arg = args.FirstOrDefault(a => a.StartsWith(MapFlag, StringComparison.OrdinalIgnoreCase));
            return string.IsNullOrWhiteSpace(arg?.Substring(MapFlag.Length)) ? null : arg.Substring(MapFlag.Length).Trim();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            SavedServerInfo saved = LocalStorage.LoadObject<SavedServerInfo>(PersistencePaths.ServerInfo);
            _settings.ServerName = ServerInfoText.SanitizeName(saved?.serverName);
            _settings.Motd = ServerInfoText.SanitizeMotd(saved?.motd);
            _settings.OocMuted = saved != null && saved.oocMuted;
            _settings = _settings.WithStationAiOf(new ServerSettings
            {
                StationAi = saved != null && saved.stationAi, StationAiCapCents = saved?.stationAiCapCents ?? 0,
            });
            _settings.EventDirector = saved?.EventDirector ?? EventDirectorSettings.Default;
            if (ScriptableSettings.GetOrFind<NetworkSettings>().NetworkType == NetworkType.DedicatedServer)
                _settings = ServerSettings.ForDedicatedServer(_settings);
            if (SandboxProfile.RequestedOnCommandLine)
            {
                // In memory only: the saved server info and settings stay as they are.
                _settings = SandboxProfile.Apply(_settings);
                Log.Information(this, "Sandbox profile applied", Logs.ServerOnly);
                if (NukeOpsProfile.RequestedOnCommandLine)
                    Log.Warning(this, "Both -sandbox and -nukeops given; the sandbox profile wins", Logs.ServerOnly);
            }
            else if (NukeOpsProfile.RequestedOnCommandLine)
            {
                // In memory only, as above.
                _settings = NukeOpsProfile.Apply(_settings);
                Log.Information(this, "Nuke Ops profile applied: {minutes} min rounds, {connected} connected to count down, "
                    + "{ready} ready players for a squad", Logs.ServerOnly, _settings.RoundLengthMinutes,
                    _settings.MinimumConnected, _settings.MinimumReadyForNukeOps);
            }
            // -map= names an official map's file or id first, then a user map; -map=user:<name> is always the user map.
            // The editor toolbar's Quickplay map plays like the flag: the default until an admin picks another.
            string bootMap = MapFrom(Environment.GetCommandLineArgs()) ?? SS3D.Application.MultiplayerPlayModePlayer.QuickplayMap;
            _bootMap = bootMap == null ? null : StationMaps.Current().Canonical(bootMap);
            ApplyServerRules();
            PublishPublicSettings();
            _serverBuild.Value = BuildInfo.Label;
            _serverStartedUnix.Value = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        }

        public override void OnStopServer()
        {
            MapEditorPermissions.PersistenceAllowed = true;
            base.OnStopServer();
        }

        /// <summary>
        /// Server: picks the default station when none is selected yet, and returns the selection (empty when no
        /// station is saved at all).
        /// </summary>
        public string EnsureMap(string[] availableMaps = null)
        {
            if (this.RefuseOnClient()) return null;
            if (string.IsNullOrEmpty(_settings.Map))
            {
                string[] maps = availableMaps ?? SubSystems.Get<PersistenceSubSystem>().ListStationTemplates().ToArray();
                _settings.Map = DefaultStation(maps, _bootMap, MapManifest.Load().DefaultTemplate);
                if (!string.IsNullOrEmpty(_bootMap) && !string.Equals(_settings.Map, _bootMap, StringComparison.OrdinalIgnoreCase))
                    Log.Warning(this, "{flag}{map} is not a saved station; playing {fallback}", Logs.ServerOnly, MapFlag, _bootMap, _settings.Map);
                _bootMap = null;
            }
            return _settings.Map;
        }

        /// <summary>
        /// Server: the round's last verdict for admins (a failed start, an Extended fallback); empty clears it.
        /// Shown as the Server Settings status until the next action reply.
        /// </summary>
        public void SetStatusNotice(string notice)
        {
            if (this.RefuseOnClient()) return;
            notice ??= "";
            if (notice == _statusNotice) return;
            _statusNotice = notice;
            _pushPending = true;
        }

        /// <summary>Server: names the outside service that radio chat goes to; empty for none.</summary>
        public void ServerSetChatService(string service)
        {
            if (this.RefuseOnClient() || _chatService.Value == service) return;
            _chatService.Value = service;
        }

        /// <summary>Server: sends pending changes, and a changed saved-map list, to every admin.</summary>
        private void Update()
        {
            if (!IsServerInitialized) return;
            // Chat starts after this service on a fresh server: hand it the saved mute quietly, without an announcement.
            if (SubSystems.TryGet(out CommsSubSystem comms) && comms.OocMuted != _settings.OocMuted)
                comms.ServerSetOocMuted(_settings.OocMuted, announce: false);
            if (!_pushPending && Time.unscaledTime < _nextMapScan) return;
            _nextMapScan = Time.unscaledTime + MapScanSeconds;
            bool anyAdmin = false;
            foreach (NetworkConnection connection in ServerManager.Clients.Values)
                anyAdmin |= IsAdministrator(connection);
            if (!anyAdmin)
            {
                _pushPending = false;
                return;
            }

            // Listing also imports archives dropped into the maps folder, so a new map shows up here.
            MapListing[] maps = SubSystems.Get<PersistenceSubSystem>().ListStationMaps().ToArray();
            if (!_pushPending && maps.SequenceEqual(_pushedMaps)) return;
            _pushPending = false;
            // Only a broadcast moves the baseline: a one-admin reply must not hide a new map from the others.
            _pushedMaps = maps;
            foreach (NetworkConnection connection in ServerManager.Clients.Values)
                if (IsAdministrator(connection)) SendServerSettings(connection, "", refresh: true, maps);
        }

        /// <summary>Server: the sender is an administrator. The admin RPCs of the round services share this check.</summary>
        internal static bool IsAdministrator(NetworkConnection sender)
        {
            return sender != null && SubSystems.TryGet(out PlayerSubSystem players)
                && SubSystems.TryGet(out PermissionSubSystem permissions)
                && permissions.IsAtLeast(players.GetCkey(sender), ServerRoleTypes.Administrator);
        }

        private static bool RoundIsIdle =>
            !SubSystems.TryGet(out RoundSubSystem rounds) || rounds.CurrentRoundState is RoundState.Stopped or RoundState.Ended;

        [AuthorityCheck(AuthorityKind.Admin)]
        [ServerRpc(RequireOwnership = false)]
        public void CmdReadServerSettings(NetworkConnection sender = null)
        {
            if (IsAdministrator(sender)) SendServerSettings(sender, "", refresh: true);
        }

        [AuthorityCheck(AuthorityKind.Admin)]
        [ServerRpc(RequireOwnership = false)]
        public void CmdSaveServerSettings(ServerSettings settings, NetworkConnection sender = null)
        {
            SaveServerSettings(settings, sender);
        }

        [AuthorityCheck(AuthorityKind.Admin)]
        [ServerRpc(RequireOwnership = false)]
        public void CmdUpdateServerSetting(ServerSetting field, ServerSettings value, NetworkConnection sender = null)
        {
            if (!IsAdministrator(sender)) return;
            if (field is ServerSetting.ServerName or ServerSetting.Motd)
            {
                SaveServerInfo(field, value);
                SendServerSettings(sender, "Server info saved.");
                return;
            }
            if (field == ServerSetting.AutoStart)
            {
                // A server rule, not round config: it applies at once, in any round state.
                _settings.AutoStart = value.AutoStart;
                _pushPending = true;
                ServerAutoStartSet?.Invoke();
                SendServerSettings(sender, value.AutoStart ? "Auto start is on." : "Auto start is off.");
                return;
            }
            if (field == ServerSetting.OocMuted)
            {
                // A server rule too: any round state, and kept with the server info so a restart doesn't unmute.
                _settings.OocMuted = value.OocMuted;
                _pushPending = true;
                if (SubSystems.TryGet(out CommsSubSystem comms)) comms.ServerSetOocMuted(value.OocMuted, announce: true);
                WriteServerInfo();
                SendServerSettings(sender, value.OocMuted ? "OOC is muted." : "OOC is on.");
                return;
            }
            if (field is ServerSetting.StationAi or ServerSetting.StationAiCapCents)
            {
                // A server rule as well; only the edited field is taken from the form.
                ServerSettings edited = _settings;
                if (field == ServerSetting.StationAi) edited.StationAi = value.StationAi;
                else edited.StationAiCapCents = value.StationAiCapCents;
                _settings = _settings.WithStationAiOf(edited);
                _pushPending = true;
                WriteServerInfo();
                SendServerSettings(sender, field != ServerSetting.StationAi ? "Station AI settings saved."
                    : value.StationAi ? "The station AI is on from the next round." : "The station AI is off.");
                return;
            }
            if (_settings.EventDirector.TryMerge(field, value.EventDirector, out EventDirectorSettings events))
            {
                ServerSetEventDirector(events);
                SendServerSettings(sender, "Station events saved.");
                return;
            }
            // Merge only the edited field with current authoritative data, never an old UI snapshot.
            ServerSettings updated = _settings;
            switch (field)
            {
                case ServerSetting.Map: updated.Map = value.Map; break;
                case ServerSetting.Mode: updated.Mode = value.Mode; break;
                case ServerSetting.PlayerCap: updated.PlayerCap = value.PlayerCap; break;
                case ServerSetting.RoundLengthMinutes: updated.RoundLengthMinutes = value.RoundLengthMinutes; break;
                case ServerSetting.AllowLateJoin: updated.AllowLateJoin = value.AllowLateJoin; break;
                case ServerSetting.MinimumConnected: updated.MinimumConnected = value.MinimumConnected; break;
                case ServerSetting.CountdownSeconds: updated.CountdownSeconds = value.CountdownSeconds; break;
                case ServerSetting.MinimumOperatives: updated.MinimumOperatives = value.MinimumOperatives; break;
                case ServerSetting.AutoEvacuationPercent: updated.AutoEvacuationPercent = value.AutoEvacuationPercent; break;
                default: SendServerSettings(sender, "Unknown setting rejected."); return;
            }
            SaveServerSettings(updated, sender);
        }

        /// <summary>Server: new station event settings, in any round state; saved, and pushed to every admin.</summary>
        public void ServerSetEventDirector(EventDirectorSettings eventDirector)
        {
            if (this.RefuseOnClient()) return;
            _settings.EventDirector = eventDirector.Sanitized();
            PublishPublicSettings();
            _pushPending = true;
            WriteServerInfo();
        }

        private void SaveServerSettings(ServerSettings settings, NetworkConnection sender)
        {
            if (!IsAdministrator(sender)) return;
            string[] availableMaps = SubSystems.Get<PersistenceSubSystem>().ListStationTemplates().ToArray();
            if (string.IsNullOrEmpty(settings.Map))
                settings.Map = DefaultStation(availableMaps, _bootMap, MapManifest.Load().DefaultTemplate);
            bool mapValid = availableMaps.Contains(settings.Map);
            if (!RoundIsIdle || !settings.IsValid || !mapValid
                || (settings.Mode != "Secret" && settings.Mode != "Extended" && settings.Mode != "Nuclear Emergency"))
            {
                SendServerSettings(sender, "Settings rejected. Edit valid values while the round is stopped.");
                return;
            }
            _statusNotice = "";
            ServerSettings previous = _settings;
            // Name/MOTD have their own path and the server rules have no form fields;
            // a whole-form save must not roll them back.
            _settings = settings.WithRulesOf(_settings);
            _voted.Forget();
            PublishPublicSettings();
            _pushPending = true;
            ServerChanged?.Invoke(previous, _settings);
            SendServerSettings(sender, "Settings saved for this server session.");
        }

        /// <summary>Name/MOTD are not round configuration: admins may edit them in any round state.</summary>
        private void SaveServerInfo(ServerSetting field, ServerSettings value)
        {
            if (field == ServerSetting.ServerName) _settings.ServerName = ServerInfoText.SanitizeName(value.ServerName);
            else _settings.Motd = ServerInfoText.SanitizeMotd(value.Motd);
            _serverName.Value = _settings.ServerName;
            _motd.Value = _settings.Motd;
            _pushPending = true;
            WriteServerInfo();
        }

        private void WriteServerInfo()
        {
            bool saved = LocalStorage.SaveObject(PersistencePaths.ServerInfo,
                new SavedServerInfo
                {
                    serverName = _settings.ServerName, motd = _settings.Motd, oocMuted = _settings.OocMuted,
                    stationAi = _settings.StationAi, stationAiCapCents = _settings.StationAiCapCents,
                    hasEventDirector = true, eventDirector = _settings.EventDirector,
                },
                overwrite: true);
            if (!saved) Debug.LogWarning("[Rounds] Could not save server info; the change applies to this session only.");
        }

        /// <summary>Copies the settings players may see into their SyncVars.</summary>
        private void PublishPublicSettings()
        {
            if (this.RefuseOnClient()) return;
            _allowLateJoin.Value = _settings.AllowLateJoin;
            _publicMode.Value = _settings.Mode;
            _antagonistOptInDefault.Value = _settings.AntagonistOptInDefault;
            _publicPlayerCap.Value = _settings.PlayerCap;
            _publicMinimumConnected.Value = _settings.MinimumConnected;
            _serverName.Value = _settings.ServerName;
            _motd.Value = _settings.Motd;
            _publicStoryteller.Value = _settings.EventDirector.PublicStoryteller;
        }

        /// <summary>Pushes the server rules other systems enforce outside the round subsystem.</summary>
        private void ApplyServerRules()
        {
            if (this.RefuseOnClient()) return;
            MapEditorPermissions.PersistenceAllowed = _settings.MapPersistence;
        }

        /// <param name="refresh">A read or push that carries no action result of its own.</param>
        /// <param name="maps">Every saved map with its class; the admin's client hides dev maps until asked.</param>
        private void SendServerSettings(NetworkConnection sender, string status, bool refresh = false, MapListing[] maps = null)
        {
            maps ??= SubSystems.Get<PersistenceSubSystem>().ListStationMaps().ToArray();
            EnsureMap(maps.Select(map => map.Name).ToArray());
            TargetServerSettings(sender, _settings, maps, string.IsNullOrEmpty(status) ? _statusNotice : status, refresh);
        }

        [TargetRpc]
        private void TargetServerSettings(NetworkConnection target, ServerSettings settings, MapListing[] maps, string status, bool refresh)
        {
            AdminSettings = settings;
            AdminMaps = maps ?? Array.Empty<MapListing>();
            // A refresh with no server error keeps the last action's result ("Settings rejected…"), which the
            // once-a-second re-read used to wipe before the admin could read it.
            if (!refresh || !string.IsNullOrEmpty(status))
                AdminSettingsStatus = status;
            if (!refresh)
                AdminActionReplies++;
            HasAdminSettings = true;
            AdminSettingsVersion++;
            AdminSettingsReceived?.Invoke();
        }

#if UNITY_EDITOR
        /// <summary>
        /// Automation only: replaces the server settings and rules the way <c>-sandbox</c> does at boot,
        /// so a pilot in the editor can run the sandbox profile without a command-line flag.
        /// </summary>
        public void ApplyServerSettingsForTesting(ServerSettings settings)
        {
            if (this.RefuseOnClient()) return;
            _settings = settings;
            _voted.Forget();
            PublishPublicSettings();
            ApplyServerRules();
            _pushPending = true;
        }
#endif
    }
}
