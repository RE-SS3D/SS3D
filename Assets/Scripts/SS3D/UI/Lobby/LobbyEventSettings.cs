using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Director;
using SS3D.Systems.Rounds;
using UnityEngine.UIElements;

namespace SS3D.UI.Lobby
{
    /// <summary>
    /// Server Settings' <b>Events</b> sub-tab (round-config.md §2, event-director.md §6): the director, a card for each storyteller,
    /// how often, the largest size and which events. Editable in any round state; nothing below the director shows while it is off.
    /// </summary>
    public sealed class LobbyEventSettings
    {
        private readonly LobbySettingRow _modeRow;
        private readonly LobbySegments _mode;
        private readonly VisualElement _used;
        private readonly Dictionary<Storyteller, Button> _tellers = new();
        private readonly LobbySegments _frequency;
        private readonly LobbySegments _largest;
        private readonly Label _eventsTitle;
        private readonly Dictionary<string, Toggle> _events = new();
        private EventDirectorSettings _settings = EventDirectorSettings.Default;

        public LobbyEventSettings()
        {
            Root = new VisualElement { name = "server-events" };
            _modeRow = new LobbySettingRow(LobbySettingRow.Group(Root, "Event director"), "Station events");
            _mode = AddChoice<DirectorMode>(_modeRow, "server-events-mode", ServerSetting.EventDirectorMode, value => _settings.Mode = value);

            _used = new VisualElement { name = "server-events-used" };
            Root.Add(_used);
            VisualElement cards = LobbyUi.Box("lobby-admin__tellers");
            LobbySettingRow.Group(_used, "Storyteller").Add(cards);
            AddTeller(cards, Storyteller.CentralCommand, "command");
            AddTeller(cards, Storyteller.Ian, "ian");
            AddTeller(cards, Storyteller.Honkmother, "honk");
            AddTeller(cards, Storyteller.Random, "random");

            VisualElement pace = LobbyUi.Box("lobby-admin__columns");
            LobbySettingRow.Group(_used, "Pace").Add(pace);
            VisualElement left = LobbyUi.Box("lobby-admin__column");
            VisualElement right = LobbyUi.Box("lobby-admin__column", "lobby-admin__column--last");
            pace.Add(left);
            pace.Add(right);
            _frequency = AddChoice<EventFrequency>(new LobbySettingRow(left, "How often"), "server-events-frequency", ServerSetting.EventFrequency, value => _settings.Frequency = value);
            _largest = AddChoice<StationEventSize>(new LobbySettingRow(right, "Largest"), "server-events-largest", ServerSetting.EventLargestSize, value => _settings.LargestSize = value);

            VisualElement grid = LobbyUi.Box("lobby-admin__events");
            VisualElement events = LobbySettingRow.Group(_used, "Events", out _eventsTitle);
            _eventsTitle.name = "server-events-count";
            events.Add(grid);
            foreach (IStationEvent stationEvent in StationEvents.Families)
            {
                string family = stationEvent.Family;
                Toggle toggle = new() { name = "server-event-" + family, text = stationEvent.DisplayName };
                toggle.AddToClassList("lobby-admin__toggle");
                toggle.AddToClassList("lobby-admin__toggle--event");
                toggle.RegisterValueChangedCallback(e => Switch(family, e.newValue));
                _events.Add(family, toggle);
                grid.Add(toggle);
            }
        }

        /// <summary>The admin changed one thing: which, and what to send for it (<see cref="EventDirectorSettings.TryMerge"/>).</summary>
        public event Action<ServerSetting, EventDirectorSettings> Changed;

        public VisualElement Root { get; }

        public void Show(in EventDirectorSettings settings, bool editable)
        {
            _settings = settings;
            _mode.Show(settings.Mode.ToString(), editable);
            _modeRow.SetNote(StorytellerText.Explain(settings.Mode));
            LobbySettingRow.Show(_used, settings.Mode != DirectorMode.Off);
            foreach ((Storyteller teller, Button card) in _tellers)
            {
                card.EnableInClassList("lobby-admin__teller--on", teller == settings.Storyteller);
                card.SetEnabled(editable);
            }

            _frequency.Show(settings.Frequency.ToString(), editable);
            _largest.Show(settings.LargestSize.ToString(), editable);
            foreach ((string family, Toggle toggle) in _events)
            {
                toggle.SetValueWithoutNotify(!settings.IsDisabled(family));
                toggle.SetEnabled(editable);
            }

            _eventsTitle.text = $"EVENTS · {_events.Values.Count(toggle => toggle.value)} OF {_events.Count} ON";
        }

        private static LobbySegments AddChoice<T>(LobbySettingRow row, string name, Action<T> set, Action changed)
            where T : struct, Enum =>
            row.AddSegments(name, Enum.GetNames(typeof(T)), choice =>
            {
                if (Enum.TryParse(choice, out T value))
                {
                    set(value);
                    changed();
                }
            });

        private LobbySegments AddChoice<T>(LobbySettingRow row, string name, ServerSetting field, Action<T> set)
            where T : struct, Enum => AddChoice(row, name, set, () => Change(field, _settings));

        private void AddTeller(VisualElement parent, Storyteller teller, string look)
        {
            Button card = new(() =>
            {
                _settings.Storyteller = teller;
                Change(ServerSetting.EventStoryteller, _settings);
            }) { name = "server-storyteller-" + look };
            card.AddToClassList("lobby-admin__teller");
            card.AddToClassList("lobby-admin__teller--" + look);
            card.Add(CardText(StorytellerText.NameOf(teller), "lobby-admin__teller-name"));
            card.Add(CardText(StorytellerText.Explain(teller), "lobby-admin__teller-text"));
            _tellers.Add(teller, card);
            parent.Add(card);
        }

        private static Label CardText(string text, string style)
        {
            Label label = LobbyUi.Text(text, style);
            label.pickingMode = PickingMode.Ignore;
            return label;
        }

        private void Switch(string family, bool on)
        {
            EventDirectorSettings sent = _settings;
            sent.Disabled = new string[] { family };
            Show(_settings.With(family, on), true);
            Changed?.Invoke(on ? ServerSetting.EventOn : ServerSetting.EventOff, sent);
        }

        private void Change(ServerSetting field, EventDirectorSettings settings)
        {
            Show(settings, true);
            Changed?.Invoke(field, settings);
        }
    }
}
