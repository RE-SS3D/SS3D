using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Director;
using SS3D.Systems.Rounds;
using SS3D.UI.Shell;
using UnityEngine.UIElements;

namespace SS3D.UI.Lobby
{
    /// <summary>
    /// Server Settings' "Station events" (round-config.md §2, event-director.md §6): the director, its storyteller with a line on
    /// how that one behaves, how often, the largest size and which events. Editable in any round state.
    /// </summary>
    public sealed class LobbyEventSettings
    {
        private readonly UiSelect _mode;
        private readonly UiSelect _storyteller;
        private readonly UiSelect _frequency;
        private readonly UiSelect _largest;
        private readonly Label _modeText;
        private readonly Label _storytellerText;
        private readonly Dictionary<string, Toggle> _events = new();
        private EventDirectorSettings _settings = EventDirectorSettings.Default;

        public LobbyEventSettings()
        {
            Root = new VisualElement { name = "server-events" };
            Root.style.flexShrink = 0;
            Root.Add(LobbyUi.SectionHead("Station events", "warning", "lobby-admin__section-head"));
            _mode = AddSelect<DirectorMode>("Events", "server-events-mode", value => value.ToString(), value => _settings.Mode = value);
            _modeText = AddText("server-events-mode-text");
            _storyteller = AddSelect<Storyteller>("Storyteller", "server-events-storyteller", StorytellerText.NameOf, value => _settings.Storyteller = value);
            _storytellerText = AddText("server-events-storyteller-text");
            _frequency = AddSelect<EventFrequency>("How often", "server-events-frequency", value => value.ToString(), value => _settings.Frequency = value);
            _largest = AddSelect<StationEventSize>("Largest", "server-events-largest", value => value.ToString(), value => _settings.LargestSize = value);
            foreach (IStationEvent stationEvent in StationEvents.Families)
            {
                string family = stationEvent.Family;
                Toggle toggle = new() { name = "server-event-" + family, text = stationEvent.DisplayName };
                toggle.AddToClassList("lobby-admin__toggle");
                toggle.RegisterValueChangedCallback(e => Change(_settings.With(family, e.newValue)));
                _events.Add(family, toggle);
                Root.Add(toggle);
            }
        }

        /// <summary>The admin changed something: all of the settings, as they are now.</summary>
        public event Action<EventDirectorSettings> Changed;

        public VisualElement Root { get; }

        public void Show(in EventDirectorSettings settings, bool editable)
        {
            _settings = settings;
            _mode.SetValueWithoutNotify(settings.Mode.ToString());
            _storyteller.SetValueWithoutNotify(settings.Storyteller.ToString());
            _frequency.SetValueWithoutNotify(settings.Frequency.ToString());
            _largest.SetValueWithoutNotify(settings.LargestSize.ToString());
            _modeText.text = StorytellerText.Explain(settings.Mode);
            _storytellerText.text = StorytellerText.Explain(settings.Storyteller);
            _mode.SetEnabled(editable);
            bool used = editable && settings.Mode != DirectorMode.Off;
            _storyteller.SetEnabled(used);
            _frequency.SetEnabled(used);
            _largest.SetEnabled(used);
            foreach ((string family, Toggle toggle) in _events)
            {
                toggle.SetValueWithoutNotify(!settings.IsDisabled(family));
                toggle.SetEnabled(used);
            }
        }

        private void Change(EventDirectorSettings settings)
        {
            Show(settings, true);
            Changed?.Invoke(settings);
        }

        private UiSelect AddSelect<T>(string label, string name, Func<T, string> nameOf, Action<T> set)
            where T : struct, Enum
        {
            UiSelect select = new(label)
            {
                name = name,
                Choices = Enum.GetNames(typeof(T)).ToList(),
                ChoiceLabel = choice => Enum.TryParse(choice, out T value) ? nameOf(value) : choice,
            };
            select.AddToClassList("lobby-admin__select");
            select.RegisterValueChangedCallback(e =>
            {
                if (e.target == select && Enum.TryParse(e.newValue, out T value))
                {
                    set(value);
                    Change(_settings);
                }
            });
            Root.Add(select);
            return select;
        }

        private Label AddText(string name)
        {
            Label text = LobbyUi.Text(string.Empty, "lobby-admin__map-load");
            text.name = name;
            Root.Add(text);
            return text;
        }
    }
}
