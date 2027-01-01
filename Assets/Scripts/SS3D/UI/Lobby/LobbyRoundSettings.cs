using System;
using System.Linq;
using SS3D.Data.Persistence;
using SS3D.Systems.Inputs;
using SS3D.Systems.Roles;
using SS3D.Systems.Rounds;
using SS3D.UI.Shell;
using UnityEngine.UIElements;

namespace SS3D.UI.Lobby
{
    /// <summary>Server Settings' <b>Round</b> sub-tab: the next round's map and mode, its rules, and how rounds start.</summary>
    public sealed class LobbyRoundSettings
    {
        private const string Off = "Off";
        private const string On = "On";
        private static readonly string[] Modes = { "Secret", "Extended", "Nuclear Emergency" };

        private readonly InputTextEntryScope _textEntry;
        private readonly VisualElement _notice;
        private readonly Label _noticeText;
        private readonly LobbySettingRow _mapRow;
        private readonly Toggle _showDev;
        private readonly UiSelect _map;
        private readonly LobbySettingRow _modeRow;
        private readonly LobbySegments _mode;
        private readonly LobbyStepper _length;
        private readonly LobbySettingRow _evacuationRow;
        private readonly LobbyStepper _evacuation;
        private readonly LobbySettingRow _operativesRow;
        private readonly LobbyStepper _operatives;
        private readonly LobbySegments _lateJoin;
        private readonly LobbySettingRow _autoStartRow;
        private readonly LobbySegments _autoStart;
        private readonly LobbySettingRow _connectedRow;
        private readonly LobbyStepper _connected;
        private readonly LobbySettingRow _countdownRow;
        private readonly LobbyStepper _countdown;
        private ServerSettings _settings = ServerSettings.Default;
        private MapListing[] _maps = Array.Empty<MapListing>();
        private bool _idle;

        public LobbyRoundSettings(InputTextEntryScope textEntry)
        {
            _textEntry = textEntry;
            Root = new VisualElement { name = "server-round-settings" };

            _notice = LobbyUi.Box("lobby-admin__notice");
            _notice.name = "server-locked-notice";
            VisualElement padlock = LobbyUi.Icon("lock");
            padlock.AddToClassList("lobby-admin__notice-icon");
            _notice.Add(padlock);
            _noticeText = LobbyUi.Text(string.Empty, "lobby-admin__notice-text");
            _notice.Add(_noticeText);
            Root.Add(_notice);

            VisualElement next = LobbySettingRow.Group(Root, "Next round");
            _mapRow = new LobbySettingRow(next, "Map");
            _mapRow.NoteText.name = "server-map-load-status";
            _showDev = new Toggle
            {
                name = "server-show-dev-maps", text = "Dev maps",
                tooltip = "List maps made for testing, such as Disposal test. Only your own list changes.",
            };
            _showDev.AddToClassList("lobby-admin__toggle");
            _showDev.AddToClassList("lobby-admin__toggle--inline");
            _showDev.RegisterValueChangedCallback(e =>
            {
                DevMapsPreference.Show = e.newValue;
                ShowMaps();
            });
            _mapRow.Control.Add(_showDev);
            // A UiSelect, not a DropdownField: the lobby's root is scaled (UiReferenceScale), which breaks a DropdownField's list.
            _map = new UiSelect { name = "server-map", ChoiceLabel = map => MapLabel(_maps, map) };
            _map.AddToClassList("settings-panel__select");
            _map.RegisterValueChangedCallback(e =>
            {
                if (e.target == _map)
                {
                    _settings.Map = e.newValue;
                    Save(ServerSetting.Map);
                }
            });
            _mapRow.Control.Add(_map);
            _modeRow = new LobbySettingRow(next, "Game mode");
            _mode = _modeRow.AddSegments("server-mode", Modes, mode =>
            {
                _settings.Mode = mode;
                Save(ServerSetting.Mode);
            });

            VisualElement columns = LobbyUi.Box("lobby-admin__columns");
            Root.Add(columns);
            VisualElement rules = LobbySettingRow.Group(columns, "Rules");
            rules.AddToClassList("lobby-admin__column");
            _length = Number(new LobbySettingRow(rules, "Round length"), "server-round-length", 1, 1440, 5, "min",
                ServerSetting.RoundLengthMinutes, value => _settings.RoundLengthMinutes = value);
            _evacuationRow = new LobbySettingRow(rules, "Automatic evacuation");
            _evacuation = Number(_evacuationRow, "server-auto-evacuation", 0, 100, 5, "%",
                ServerSetting.AutoEvacuationPercent, value => _settings.AutoEvacuationPercent = value);
            _operativesRow = new LobbySettingRow(rules, "Minimum operatives", "Fewer runs Extended");
            _operatives = Number(_operativesRow, "server-minimum-operatives", 1, SquadDraw.MaxSize, 1, string.Empty,
                ServerSetting.MinimumOperatives, value => _settings.MinimumOperatives = value);
            _lateJoin = new LobbySettingRow(rules, "Late join").AddSegments("server-late-join", new string[] { Off, On }, value =>
            {
                _settings.AllowLateJoin = value == On;
                Save(ServerSetting.AllowLateJoin);
            });

            VisualElement starting = LobbySettingRow.Group(columns, "Starting");
            starting.AddToClassList("lobby-admin__column");
            starting.AddToClassList("lobby-admin__column--last");
            _autoStartRow = new LobbySettingRow(starting, "Auto start");
            _autoStart = _autoStartRow.AddSegments("server-auto-start", new string[] { Off, On }, value =>
            {
                _settings.AutoStart = value == On;
                Save(ServerSetting.AutoStart);
            });
            _connectedRow = new LobbySettingRow(starting, "Players needed", "Connected, ready or not");
            _connected = Number(_connectedRow, "server-minimum-connected", 1, 256, 1, string.Empty,
                ServerSetting.MinimumConnected, value => _settings.MinimumConnected = value);
            _countdownRow = new LobbySettingRow(starting, "Countdown");
            _countdown = Number(_countdownRow, "server-countdown", 5, 3600, 15, "s",
                ServerSetting.CountdownSeconds, value => _settings.CountdownSeconds = value);
        }

        /// <summary>The admin changed one setting: which, and all of them as they are now.</summary>
        public event Action<ServerSetting, ServerSettings> Changed;

        public VisualElement Root { get; }

        /// <summary>A map as the picker names it: an official map by its display name and class, a user map by its label ("Firststation — your copy").</summary>
        public static string MapLabel(MapListing[] maps, string mapName)
        {
            MapListing listing = Array.Find(maps, map => map.Name == mapName);
            if (string.IsNullOrEmpty(listing.Label))
            {
                return StationMaps.Title(mapName);
            }

            return listing.Class switch
            {
                MapClass.Station => $"{listing.Label} (official)",
                MapClass.Dev => $"{listing.Label} (dev)",
                _ => listing.Label,
            };
        }

        public void Show(in ServerSettings settings, MapListing[] maps, RoundState round, bool loaded)
        {
            _settings = settings;
            _maps = maps;
            _idle = round is RoundState.Stopped or RoundState.Ended;
            bool editable = _idle && loaded;
            LobbySettingRow.Show(_notice, !_idle);
            _noticeText.text = (round is RoundState.WarmingUp or RoundState.Preparing ? "A round is starting." : "A round is running.")
                + " Dimmed settings can change once it is over.";

            ShowMaps();
            _map.SetEnabled(editable);
            _mode.Show(settings.Mode, editable);
            _modeRow.SetNote(settings.Mode switch
            {
                "Secret" => "The server picks. Players only see “Secret”.",
                "Extended" => "No antagonists.",
                _ => "Players see this mode.",
            });

            _length.Show(settings.RoundLengthMinutes, editable);
            _evacuation.Show(settings.AutoEvacuationPercent, editable);
            _evacuationRow.SetNote(settings.AutoEvacuationPercent > 0 ? "Calls the shuttle when this few are alive" : Off);
            _operatives.Show(settings.MinimumOperatives, editable);
            LobbySettingRow.Show(_operativesRow.Root, settings.Mode != "Extended");
            _lateJoin.Show(settings.AllowLateJoin ? On : Off, editable);

            // A server rule: it can change in any round state.
            _autoStart.Show(settings.AutoStart ? On : Off, loaded);
            _autoStartRow.SetNote(settings.AutoStart ? "Now, and after every round" : "An admin starts each round");
            _connected.Show(settings.MinimumConnected, editable);
            _countdown.Show(settings.CountdownSeconds, editable);
            LobbySettingRow.Show(_connectedRow.Root, settings.AutoStart);
            LobbySettingRow.Show(_countdownRow.Root, settings.AutoStart);
        }

        /// <summary>The map's note says whether it can start a round, and why not.</summary>
        public void ShowMapLoad(StationLoadState state, string station, string why)
        {
            (string text, LobbyNoteTone tone) = state switch
            {
                StationLoadState.Loading => ($"Loading map: {station}…", LobbyNoteTone.Warning),
                StationLoadState.Initializing => ($"Initializing station: {station}…", LobbyNoteTone.Warning),
                StationLoadState.Ready => ($"Map ready: {station}", LobbyNoteTone.Ok),
                StationLoadState.Failed => ("The map didn’t load. Pick a map and try again.", LobbyNoteTone.Danger),
                StationLoadState.Unplayable => ((string.IsNullOrEmpty(why) ? $"{station} can’t start a round yet." : why)
                    + "\n“Edit map anyway” opens it in an Extended round to fix it.", LobbyNoteTone.Danger),
                _ => ("No map loaded", LobbyNoteTone.Neutral),
            };
            _mapRow.SetNote(text, tone);
        }

        private void ShowMaps()
        {
            _map.Choices = _maps.Where(listing => DevMapsPreference.Lists(listing, _settings.Map)).Select(listing => listing.Name).ToList();
            _map.SetValueWithoutNotify(_settings.Map ?? string.Empty);
            _showDev.SetValueWithoutNotify(DevMapsPreference.Show);
            LobbySettingRow.Show(_showDev, _idle);
        }

        private LobbyStepper Number(LobbySettingRow row, string name, int least, int most, int step, string unit,
            ServerSetting field, Action<int> set)
        {
            LobbyStepper stepper = new(name, least, most, step, unit, _textEntry);
            stepper.Changed += value =>
            {
                set(value);
                Save(field);
            };
            row.Control.Add(stepper);
            return stepper;
        }

        private void Save(ServerSetting field) => Changed?.Invoke(field, _settings);
    }
}
