using System;
using SS3D.Systems.Inputs;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.Lobby
{
    /// <summary>A number with its unit: step it with − and +, or type it. What is typed is kept within the limits.</summary>
    public sealed class LobbyStepper : VisualElement
    {
        /// <summary>How long a change holds against snapshots the server sent before it knew.</summary>
        private const float HoldSeconds = 2f;

        private readonly IntegerField _field;
        private readonly int _least;
        private readonly int _most;
        private readonly int _step;
        private bool _editing;
        private int _changedTo;
        private float _holdUntil;

        /// <param name="fieldName">The number field's name; the stepper itself has none.</param>
        public LobbyStepper(string fieldName, int least, int most, int step, string unit, InputTextEntryScope textEntry)
        {
            _least = least;
            _most = most;
            _step = step;
            AddToClassList("lobby-admin__stepper");
            Add(StepButton("−", -1));
            _field = new IntegerField { name = fieldName, isDelayed = true };
            _field.AddToClassList("lobby-admin__step-value");
            _field.RegisterValueChangedCallback(e => Change(e.newValue));
            LobbyUi.HoldTextEntry(_field, textEntry);
            _field.RegisterCallback<FocusInEvent>(_ => _editing = true);
            _field.RegisterCallback<FocusOutEvent>(_ => _editing = false);
            // A focused field removed from the panel gets no FocusOut.
            RegisterCallback<DetachFromPanelEvent>(_ => _editing = false);
            Add(_field);
            Add(LobbyUi.Text(unit, "lobby-admin__step-unit"));
            Add(StepButton("+", 1));
        }

        /// <summary>The admin changed it.</summary>
        public event Action<int> Changed;

        public int Value => _field.value;

        /// <summary>The server's value. It never replaces a number being typed, nor one just changed here.</summary>
        public void Show(int value, bool editable)
        {
            SetEnabled(editable);
            EnableInClassList("lobby-admin__locked", !editable);
            if (_editing || (value != _changedTo && Time.unscaledTime < _holdUntil))
            {
                return;
            }

            _holdUntil = 0f;
            _field.SetValueWithoutNotify(value);
        }

        /// <summary>One step up (1) or down (-1), to the next whole step: 1 minute goes to 5, not 6.</summary>
        public void Step(int direction)
        {
            int next = direction > 0
                ? (Mathf.FloorToInt(Value / (float)_step) + 1) * _step
                : (Mathf.CeilToInt(Value / (float)_step) - 1) * _step;
            Change(next);
        }

        private Button StepButton(string text, int direction)
        {
            Button button = new(() => Step(direction)) { text = text };
            button.AddToClassList("lobby-admin__step");
            return button;
        }

        private void Change(int value)
        {
            _changedTo = Mathf.Clamp(value, _least, _most);
            _holdUntil = Time.unscaledTime + HoldSeconds;
            _field.SetValueWithoutNotify(_changedTo);
            Changed?.Invoke(_changedTo);
        }
    }
}
