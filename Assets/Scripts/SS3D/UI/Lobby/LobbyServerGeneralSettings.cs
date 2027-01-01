using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Inputs;
using SS3D.Systems.Rounds;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.Lobby
{
    /// <summary>Server Settings' <b>Server</b> sub-tab: the name and message players see, the player cap, global OOC and the station AI.</summary>
    public sealed class LobbyServerGeneralSettings
    {
        private const float PendingTextSeconds = 5f;
        private const string Open = "Open";
        private const string Muted = "Muted";
        private const string Off = "Off";
        private const string On = "On";

        private readonly InputTextEntryScope _textEntry;
        private readonly Dictionary<ServerSetting, (string Value, float Expires)> _pendingText = new();
        private readonly HashSet<VisualElement> _editing = new();
        private readonly TextField _name;
        private readonly TextField _motd;
        private readonly LobbySettingRow _capRow;
        private readonly LobbyStepper _cap;
        private readonly LobbySegments _ooc;
        private readonly LobbySegments _stationAi;
        private readonly LobbyStepper _stationAiCap;
        private ServerSettings _settings = ServerSettings.Default;
        private bool _loaded;

        public LobbyServerGeneralSettings(InputTextEntryScope textEntry)
        {
            _textEntry = textEntry;
            Root = new VisualElement { name = "server-general-settings" };
            VisualElement shown = LobbySettingRow.Group(Root, "What players see");
            _name = AddText(shown, "Server name", "server-name", ServerSetting.ServerName, ServerInfoText.MaxNameLength, false);
            _motd = AddText(shown, "Message of the day", "server-motd", ServerSetting.Motd, ServerInfoText.MaxMotdLength, true);

            VisualElement players = LobbySettingRow.Group(Root, "Players");
            _capRow = new LobbySettingRow(players, "Player cap");
            _cap = new LobbyStepper("server-player-cap", 1, 256, 1, string.Empty, textEntry);
            _cap.Changed += value =>
            {
                _settings.PlayerCap = value;
                Changed?.Invoke(ServerSetting.PlayerCap, _settings);
            };
            _capRow.Control.Add(_cap);
            _ooc = new LobbySettingRow(players, "Global OOC", "LOOC, dead chat and admin chat always work.")
                .AddSegments("server-ooc-muted", new string[] { Open, Muted }, value =>
                {
                    _settings.OocMuted = value == Muted;
                    Changed?.Invoke(ServerSetting.OocMuted, _settings);
                });

            VisualElement ai = LobbySettingRow.Group(Root, "Station AI");
            _stationAi = new LobbySettingRow(ai, "Played by a language model", "From the next round. Needs a key file on the server. Radio chat goes to the service, and players are told so.")
                .AddSegments("server-station-ai", new string[] { Off, On }, value =>
                {
                    _settings.StationAi = value == On;
                    Changed?.Invoke(ServerSetting.StationAi, _settings);
                });
            _stationAiCap = new LobbyStepper("server-station-ai-cap", 1, ServerSettings.MaxStationAiCapCents, 10, string.Empty, textEntry);
            _stationAiCap.Changed += value =>
            {
                _settings.StationAiCapCents = value;
                Changed?.Invoke(ServerSetting.StationAiCapCents, _settings);
            };
            new LobbySettingRow(ai, "Spending cap", "US cents a round. Past it the AI goes offline until the next one.").Control.Add(_stationAiCap);
        }

        /// <summary>The admin changed one setting: which, and all of them as they are now.</summary>
        public event Action<ServerSetting, ServerSettings> Changed;

        public VisualElement Root { get; }

        public void Show(in ServerSettings settings, bool idle, bool loaded)
        {
            _settings = settings;
            _loaded = loaded;
            ApplyPendingText();
            ShowText(_name, _settings.ServerName);
            ShowText(_motd, _settings.Motd);
            _cap.Show(settings.PlayerCap, idle && loaded);
            _capRow.SetNote(idle ? null : "Can change once the round is over");
            _ooc.Show(settings.OocMuted ? Muted : Open, loaded);
            _stationAi.Show(settings.StationAi ? On : Off, loaded);
            _stationAiCap.Show(settings.StationAiCapCents, loaded);
        }

        private static string TextOf(in ServerSettings settings, ServerSetting field) =>
            field == ServerSetting.ServerName ? settings.ServerName : settings.Motd;

        private void SetText(ServerSetting field, string value)
        {
            if (field == ServerSetting.ServerName)
            {
                _settings.ServerName = value;
            }
            else
            {
                _settings.Motd = value;
            }
        }

        private void ShowText(TextField field, string value)
        {
            // Never replace text the admin is typing: it would reset it and break the caret.
            if (!_editing.Contains(field))
            {
                field.SetValueWithoutNotify(value ?? string.Empty);
            }

            field.SetEnabled(_loaded);
        }

        /// <summary>Commits on Enter (name) or focus loss (both); editable in any round state.</summary>
        private TextField AddText(VisualElement parent, string label, string name, ServerSetting field, int maxLength, bool multiline)
        {
            // Not isDelayed: multiline delayed fields do not reliably commit on blur, so commit explicitly.
            TextField input = new(label) { name = name, maxLength = maxLength, multiline = multiline };
            input.AddToClassList("lobby-admin__text");
            input.EnableInClassList("lobby-admin__text--multiline", multiline);
            input.RegisterCallback<FocusOutEvent>(_ => Commit(field, input.value));
            if (!multiline)
            {
                input.RegisterCallback<KeyDownEvent>(e =>
                {
                    if (e.keyCode is KeyCode.Return or KeyCode.KeypadEnter)
                    {
                        input.Blur();
                    }
                }, TrickleDown.TrickleDown);
            }

            LobbyUi.EditorInput(input);
            LobbyUi.HoldTextEntry(input, _textEntry);
            input.RegisterCallback<FocusInEvent>(_ => _editing.Add(input));
            input.RegisterCallback<FocusOutEvent>(_ => _editing.Remove(input));
            // A focused field removed from the panel gets no FocusOut.
            input.RegisterCallback<DetachFromPanelEvent>(_ => _editing.Remove(input));
            parent.Add(input);
            return input;
        }

        private void Commit(ServerSetting field, string value)
        {
            if (!_loaded || value == TextOf(_settings, field))
            {
                return;
            }

            _pendingText[field] = (value, Time.unscaledTime + PendingTextSeconds);
            SetText(field, value);
            Changed?.Invoke(field, _settings);
        }

        /// <summary>
        /// Keeps a committed name or MOTD over the periodic admin snapshot until the server echoes it, so a reply that
        /// was already in flight does not snap the field back to the old text.
        /// </summary>
        private void ApplyPendingText()
        {
            foreach (ServerSetting field in _pendingText.Keys.ToArray())
            {
                (string value, float expires) = _pendingText[field];
                string sanitized = field == ServerSetting.ServerName ? ServerInfoText.SanitizeName(value) : ServerInfoText.SanitizeMotd(value);
                if (TextOf(_settings, field) == sanitized || Time.unscaledTime > expires)
                {
                    _pendingText.Remove(field);
                    continue;
                }

                SetText(field, value);
            }
        }
    }
}
