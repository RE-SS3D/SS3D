using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace SS3D.UI.Lobby
{
    /// <summary>One button per choice, the picked one white; locked it dims and takes no clicks.</summary>
    public sealed class LobbySegments : VisualElement
    {
        private readonly List<Button> _buttons = new();
        private readonly string[] _choices;

        public LobbySegments(string[] choices)
        {
            _choices = choices;
            AddToClassList("settings-panel__control");
            AddToClassList("settings-panel__segments");
            foreach (string choice in choices)
            {
                Button button = new(() => Pick(choice));
                button.AddToClassList("settings-panel__segment");
                Label text = new(choice) { pickingMode = PickingMode.Ignore };
                text.AddToClassList("settings-panel__segment-text");
                button.Add(text);
                _buttons.Add(button);
                Add(button);
            }
        }

        /// <summary>The admin picked another choice.</summary>
        public event Action<string> Picked;

        public IReadOnlyList<string> Choices => _choices;

        public string Value { get; private set; }

        public void Show(string value, bool editable)
        {
            Value = value;
            SetEnabled(editable);
            EnableInClassList("lobby-admin__locked", !editable);
            for (int i = 0; i < _buttons.Count; i++)
            {
                _buttons[i].EnableInClassList("settings-panel__segment--on", _choices[i] == value);
            }
        }

        /// <summary>As a click on <paramref name="choice"/>.</summary>
        public void Pick(string choice)
        {
            if (!enabledSelf || choice == Value || Array.IndexOf(_choices, choice) < 0)
            {
                return;
            }

            Show(choice, true);
            Picked?.Invoke(choice);
        }
    }
}
