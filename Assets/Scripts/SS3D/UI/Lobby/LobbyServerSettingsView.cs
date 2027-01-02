using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Data.Persistence;
using SS3D.Systems.Inputs;
using SS3D.Systems.Rounds;
using SS3D.UI.SettingsPanel;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.Lobby
{
    /// <summary>
    /// The admin's Server Settings tab (round-config.md, UI bible "lobby"): a strip with the round and the buttons that do
    /// something now, over three sub-tabs, <see cref="LobbyRoundSettings"/>, <see cref="LobbyEventSettings"/> and
    /// <see cref="LobbyServerGeneralSettings"/>. Built once; the host feeds it snapshots. Every sub-tab stays built while
    /// hidden, so a field keeps its text over a switch.
    /// </summary>
    public sealed class LobbyServerSettingsView
    {
        private const string SavesAtOnce = "Changes save at once";

        private readonly Dictionary<string, (Button Tab, VisualElement Pane)> _tabs = new();
        private readonly LobbyRoundSettings _round;
        private readonly LobbyEventSettings _events;
        private readonly LobbyServerGeneralSettings _general;
        private readonly VisualElement _strip;
        private readonly Label _state;
        private readonly Label _detail;
        private readonly Label _statusLabel;
        private readonly ScrollView _scroll;

        /// <summary>The strip's tone as last painted; null before the first. A change flashes the strip.</summary>
        private LobbyTone? _toneShown;
        private ServerSettings _settings = ServerSettings.Default;
        private MapListing[] _maps = Array.Empty<MapListing>();
        private bool _hasSettings;
        private string _status = "Loading server settings…";
        private LobbySessionInfo _session;
        private int _ready;
        private int _online;
        private StationLoadState _stationLoadState;
        private string _stationName = "";

        public LobbyServerSettingsView(InputTextEntryScope textEntry)
        {
            // The rows are the player Settings', and so is their sheet.
            Root = LobbyUi.Box("lobby-admin", "settings-theme", "settings-panel");
            Root.name = "server-settings-form";
            StyleSheet rows = Resources.Load<StyleSheet>(PlayerSettingsPanel.StyleResource);
            if (rows != null)
            {
                Root.styleSheets.Add(rows);
            }

            _strip = LobbyUi.Box("lobby-admin__strip", "lb-tone--neutral");
            VisualElement copy = LobbyUi.Box("lobby-admin__strip-state");
            _state = LobbyUi.Titling("", "lobby-admin__round-state");
            _state.name = "server-round-state";
            copy.Add(_state);
            _detail = LobbyUi.Mono("", "lobby-admin__round-detail");
            _detail.name = "server-round-detail";
            copy.Add(_detail);
            _strip.Add(copy);
            AddRoundActions();
            Root.Add(_strip);

            VisualElement tabs = LobbyUi.Box("settings-panel__tabs", "lobby-admin__tabs");
            Root.Add(tabs);
            _scroll = new ScrollView { name = "server-settings-scroll", horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            _scroll.AddToClassList("settings-panel__scroll");
            VisualElement content = LobbyUi.Box("settings-panel__content", "lobby-admin__content");
            _scroll.Add(content);
            Root.Add(_scroll);

            _round = new LobbyRoundSettings(textEntry);
            _round.Changed += Save;
            _events = new LobbyEventSettings();
            _events.Changed += SaveEvents;
            _general = new LobbyServerGeneralSettings(textEntry);
            _general.Changed += Save;
            _general.RestartRequested += action => RoundAdminRequested?.Invoke(action);
            AddTab(tabs, content, "round", "Round", _round.Root);
            AddTab(tabs, content, "events", "Events", _events.Root);
            AddTab(tabs, content, "server", "Server", _general.Root);
            _statusLabel = LobbyUi.Text("", "lobby-admin__status");
            _statusLabel.name = "server-settings-status";
            tabs.Add(_statusLabel);
            SelectTab("round");
            Refresh();
        }

        public event Action<ServerSetting, ServerSettings> Changed;

        public event Action<RoundAdminAction> RoundAdminRequested;

        public VisualElement Root { get; }

        public void SetServerSettings(ServerSettings settings, MapListing[] maps, string status)
        {
            _settings = settings;
            _maps = maps ?? Array.Empty<MapListing>();
            _hasSettings = true;
            _status = status ?? "";
            Refresh();
        }

        public void SetSession(in LobbySessionInfo session, int ready, int online)
        {
            _session = session;
            _ready = ready;
            _online = online;
            Refresh();
        }

        public void SetStationLoadState(StationLoadState state, string stationName)
        {
            _stationLoadState = state;
            _stationName = stationName ?? "";
            Refresh();
        }

        /// <summary>Opens a sub-tab: "round", "events" or "server".</summary>
        public void SelectTab(string key)
        {
            foreach ((string each, (Button tab, VisualElement pane)) in _tabs)
            {
                tab.EnableInClassList("settings-panel__tab--active", each == key);
                LobbySettingRow.Show(pane, each == key);
            }

            StopConfirming();
            _scroll.scrollOffset = Vector2.zero;
        }

        /// <summary>The settings were left: a first click on Restart now doesn't wait for the admin to come back.</summary>
        public void StopConfirming() => _general.StopConfirming();

        private void AddTab(VisualElement tabs, VisualElement content, string key, string label, VisualElement pane)
        {
            Button tab = new(() => SelectTab(key)) { name = "server-tab-" + key, text = label };
            tab.AddToClassList("settings-panel__tab");
            Label text = LobbyUi.Text(label, "settings-panel__tab-text");
            text.pickingMode = PickingMode.Ignore;
            tab.Add(text);
            tabs.Add(tab);
            content.Add(pane);
            _tabs.Add(key, (tab, pane));
        }

        private void AddRoundActions()
        {
            // By consequence: Start is the call to action, forcing or holding warn, stopping danger.
            // The 30 s round-end summary: hold it for a discussion, resume to return everyone to the lobby.
            AddRoundAction("Hold Summary", "server-hold-end", RoundAdminAction.HoldEnd, "warn");
            AddRoundAction("Resume Summary", "server-resume-end", RoundAdminAction.ResumeEnd);
            AddRoundAction("Extend Timer", "server-extend", RoundAdminAction.ExtendTimer);
            AddRoundAction("Cancel Countdown", "server-cancel", RoundAdminAction.CancelCountdown, "warn");
            AddRoundAction("Force Start", "server-force", RoundAdminAction.ForceStart, "warn");
            // Only offered after a start found the map unplayable (creative-mode §8's block, with a way back into the editor).
            AddRoundAction("Edit Map Anyway", "server-edit-anyway", RoundAdminAction.EditMapAnyway);
            // Ends the round and skips the 30 s summary wait, or just the wait once the round is ending (held or not).
            AddRoundAction("Force End", "server-force-end", RoundAdminAction.ForceEnd, "danger");
            AddRoundAction("Stop Round", "server-stop", RoundAdminAction.Stop, "danger");
            AddRoundAction("Start Round", "server-start", RoundAdminAction.Start, "start");
        }

        /// <param name="look">"start", "warn" or "danger" for lobby-admin__button--&lt;look&gt;; null for a plain button.</param>
        private void AddRoundAction(string text, string name, RoundAdminAction action, string look = null)
        {
            Button button = new(() => RoundAdminRequested?.Invoke(action)) { name = name, text = text.ToUpperInvariant() };
            button.AddToClassList("lobby-admin__button");
            button.AddToClassList("lb-titling");
            if (look != null)
            {
                button.AddToClassList("lobby-admin__button--" + look);
            }

            _strip.Add(button);
        }

        private void Save(ServerSetting field, ServerSettings settings)
        {
            if (!_hasSettings)
            {
                return;
            }

            // Shown at once, not on the server's reply: a pick can bring other rows with it.
            _settings = settings;
            Refresh();
            Changed?.Invoke(field, settings);
        }

        /// <summary>As <see cref="Save"/>, but an event's switch sends that event alone, so what is shown is worked out here.</summary>
        private void SaveEvents(ServerSetting field, EventDirectorSettings value)
        {
            if (!_hasSettings || !_settings.EventDirector.TryMerge(field, value, out EventDirectorSettings merged))
            {
                return;
            }

            ServerSettings sent = _settings;
            sent.EventDirector = value;
            _settings.EventDirector = merged;
            Refresh();
            Changed?.Invoke(field, sent);
        }

        private void Refresh()
        {
            bool idle = _session.State is RoundState.Stopped or RoundState.Ended;
            ShowRound(idle);
            _round.Show(_settings, _maps, _session.State, _hasSettings);
            _round.ShowMapLoad(_stationLoadState, _stationName, _status);
            _events.Show(_settings.EventDirector, _hasSettings);
            _general.Show(_settings, idle, _hasSettings);
            _general.ShowRestart(_session);

            // Why a map can't start is the map row's note.
            bool saysMore = !string.IsNullOrEmpty(_status) && _stationLoadState != StationLoadState.Unplayable;
            _statusLabel.text = saysMore ? _status : SavesAtOnce;
            _statusLabel.tooltip = saysMore ? _status : "";
        }

        /// <summary>The strip: the state in words, how many are ready, and only the buttons that do something now.</summary>
        private void ShowRound(bool idle)
        {
            RoundState round = _session.State;
            bool warming = round == RoundState.WarmingUp;
            bool ending = round == RoundState.Ending;
            bool ongoing = round == RoundState.Ongoing;
            _state.text = (warming ? "Starting in" : round switch
            {
                RoundState.Preparing => "Loading station",
                RoundState.Ongoing => "Round in progress",
                RoundState.Ending => "Ending round",
                _ => "Waiting for players",
            }).ToUpperInvariant();
            _detail.text = Detail(idle) + (idle || warming ? $" · {_ready}/{_online} ready" : "");
            PaintTone(LobbySidebarModel.Round(_session, _session.AutoStartSecondsLeft).Tone);

            Offer("server-hold-end", ending && !_session.EndHeld);
            Offer("server-resume-end", ending && _session.EndHeld);
            Offer("server-extend", warming);
            // Cancel also holds the idle auto-start countdown.
            Offer("server-cancel", warming || (idle && _session.AutoStartSecondsLeft > 0));
            Offer("server-force", warming);
            Offer("server-edit-anyway", idle && _hasSettings && _stationLoadState == StationLoadState.Unplayable);
            Offer("server-force-end", ongoing || ending);
            Offer("server-stop", ongoing);
            Offer("server-start", idle, _hasSettings && _maps.Any(listing => listing.Name == _settings.Map));
        }

        private string Detail(bool idle)
        {
            if (idle && _session.AutoStartSecondsLeft > 0)
            {
                return $"Auto start in {LobbySidebarModel.Clock(_session.AutoStartSecondsLeft)}";
            }

            if (idle && !_session.AutoStartEnabled)
            {
                return "Manual start";
            }

            if (idle)
            {
                return _session.AutoStartHeld ? "Auto start held. Start resumes it."
                    : $"Auto start at {Math.Max(1, _session.MinimumConnected)} connected";
            }

            return _session.State switch
            {
                RoundState.WarmingUp => LobbySidebarModel.Clock(_session.TimerSeconds),
                RoundState.Ongoing => $"{LobbySidebarModel.LongClock(_session.TimerSeconds)} elapsed",
                RoundState.Ending => RoundSummaryModel.Countdown(_session.EndSecondsLeft, _session.EndHeld, shortForm: false),
                _ => "Please wait…",
            };
        }

        private void Offer(string name, bool shown, bool enabled = true)
        {
            Button button = _strip.Q<Button>(name);
            LobbySettingRow.Show(button, shown);
            button.SetEnabled(shown && enabled);
        }

        /// <summary>
        /// The strip takes the round's tone, as the sidebar's round does (info counting down, warn loading or ending, ok
        /// in progress), and flashes once when it changes.
        /// </summary>
        private void PaintTone(LobbyTone tone)
        {
            _strip.EnableInClassList("lb-tone--neutral", tone == LobbyTone.Neutral);
            _strip.EnableInClassList("lb-tone--info", tone == LobbyTone.Info);
            _strip.EnableInClassList("lb-tone--warning", tone == LobbyTone.Warning);
            _strip.EnableInClassList("lb-tone--live", tone == LobbyTone.Live);
            if (_toneShown.HasValue && _toneShown.Value != tone)
            {
                UiMotion.Flash(_strip, 220);
            }

            _toneShown = tone;
        }
    }
}
