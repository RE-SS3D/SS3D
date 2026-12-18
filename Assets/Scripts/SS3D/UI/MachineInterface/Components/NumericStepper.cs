using SS3D.Systems.Inputs;
using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Components
{
    /// <summary>
    /// − and + step a machine setting by one step (ten with Shift held); MIN and MAX ask for <see cref="LimitDelta"/>
    /// steps, which every server handler clamps to the setting's range, so one press runs it to the end. With
    /// <see cref="Typed"/> set, a click on the number itself opens it for typing: Enter or a click elsewhere sends it,
    /// Escape leaves it as it was.
    /// </summary>
    [UxmlElement]
    public partial class NumericStepper : VisualElement
    {
        /// <summary>Steps MIN and MAX ask for: past the end of every stepped range, small enough to stay finite.</summary>
        public const float LimitDelta = 100000f;

        /// <summary>Steps a click takes with Shift held.</summary>
        public const float ShiftSteps = 10f;

        /// <summary>How long a left field still holds the keyboard, so the Escape that left it doesn't close the panel too.</summary>
        private const long ReleaseKeyboardMs = 50;

        private const int MaxTypedLength = 7;

        public event Action<float> DeltaRequested;

        /// <summary>A whole number was typed in; the receiver clamps it.</summary>
        public event Action<int> ValueEntered;

        private readonly Label _hint;
        private readonly Label _value;
        private readonly Button _decButton;
        private readonly Button _incButton;
        private readonly Button _minButton;
        private readonly Button _maxButton;
        private readonly TextField _field;
        private readonly InputTextEntryScope _textEntry = new();
        private bool _typing;

        public NumericStepper()
        {
            AddToClassList("numeric-stepper");

            VisualElement labels = new();
            labels.AddToClassList("numeric-stepper__labels");

            _hint = new Label();
            _hint.AddToClassList("numeric-stepper__hint");
            _hint.AddToClassList("font-body");
            _hint.style.display = DisplayStyle.None;

            labels.Add(_hint);

            _minButton = LimitButton("MIN", -LimitDelta);
            _maxButton = LimitButton("MAX", LimitDelta);

            _decButton = new Button(() => DeltaRequested?.Invoke(-ClickSteps())) { text = "−" };
            _decButton.AddToClassList("numeric-stepper__button");
            _decButton.AddToClassList("font-terminal");

            _value = new Label("0");
            _value.AddToClassList("numeric-stepper__value");
            _value.AddToClassList("font-terminal");

            _value.RegisterCallback<ClickEvent>(_ => BeginTyping());

            _field = new TextField { maxLength = MaxTypedLength };
            _field.AddToClassList("numeric-stepper__field");
            _field.AddToClassList("font-terminal");
            _field.style.display = DisplayStyle.None;
            _field.RegisterCallback<FocusOutEvent>(_ => EndTyping(send: true));
            _field.RegisterCallback<KeyDownEvent>(HandleTypingKey, TrickleDown.TrickleDown);
            RegisterCallback<DetachFromPanelEvent>(_ => _textEntry.Exit());

            _incButton = new Button(() => DeltaRequested?.Invoke(ClickSteps())) { text = "+" };
            _incButton.AddToClassList("numeric-stepper__button");
            _incButton.AddToClassList("font-terminal");

            VisualElement controls = new();
            controls.AddToClassList("numeric-stepper__controls");
            controls.Add(_minButton);
            controls.Add(_decButton);
            controls.Add(_value);
            controls.Add(_field);
            controls.Add(_incButton);
            controls.Add(_maxButton);

            Add(labels);
            Add(controls);
        }

        [UxmlAttribute]
        public string HintText
        {
            get => _hint.text;
            set
            {
                _hint.text = value;
                _hint.style.display = string.IsNullOrEmpty(value) ? DisplayStyle.None : DisplayStyle.Flex;
            }
        }

        [UxmlAttribute]
        public string ValueText
        {
            get => _value.text;
            set => _value.text = value;
        }

        /// <summary>The number can be typed as well as stepped.</summary>
        [UxmlAttribute]
        public bool Typed
        {
            get => ClassListContains("numeric-stepper--typed");
            set => EnableInClassList("numeric-stepper--typed", value);
        }

        [UxmlAttribute]
        public bool Locked
        {
            get => ClassListContains("numeric-stepper--locked");
            set
            {
                EnableInClassList("numeric-stepper--locked", value);
                _decButton.SetEnabled(!value);
                _incButton.SetEnabled(!value);
                _minButton.SetEnabled(!value);
                _maxButton.SetEnabled(!value);
                if (value)
                    EndTyping(send: false);
            }
        }

        /// <summary>The whole number in <paramref name="text"/>, which may carry a unit ("150 kPa").</summary>
        public static bool TryReadNumber(string text, out int number)
        {
            number = 0;
            string first = (text ?? string.Empty).Trim().Split(' ')[0];
            if (!float.TryParse(first, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed)
                || float.IsNaN(parsed) || Mathf.Abs(parsed) > LimitDelta)
            {
                return false;
            }

            number = Mathf.RoundToInt(parsed);
            return true;
        }

        private void BeginTyping()
        {
            if (!Typed || Locked || _typing || !TryReadNumber(_value.text, out int current))
                return;

            _typing = true;
            _field.SetValueWithoutNotify(current.ToString(CultureInfo.InvariantCulture));
            _value.style.display = DisplayStyle.None;
            _field.style.display = DisplayStyle.Flex;
            _textEntry.Enter();

            // Focus only takes once the field has been laid out.
            _field.schedule.Execute(() =>
            {
                _field.Focus();
                _field.SelectAll();
            });
        }

        private void EndTyping(bool send)
        {
            if (!_typing)
                return;

            _typing = false;
            _field.style.display = DisplayStyle.None;
            _value.style.display = DisplayStyle.Flex;
            schedule.Execute(() =>
            {
                if (!_typing)
                    _textEntry.Exit();
            }).ExecuteLater(ReleaseKeyboardMs);

            if (send && TryReadNumber(_field.value, out int typed)
                && !(TryReadNumber(_value.text, out int shown) && shown == typed))
            {
                ValueEntered?.Invoke(typed);
            }
        }

        private void HandleTypingKey(KeyDownEvent press)
        {
            bool enter = press.keyCode is KeyCode.Return or KeyCode.KeypadEnter;
            if (!enter && press.keyCode != KeyCode.Escape)
                return;

            press.StopPropagation();
            EndTyping(send: enter);
        }

        private static float ClickSteps() => Keyboard.current != null && Keyboard.current.shiftKey.isPressed ? ShiftSteps : 1f;

        private Button LimitButton(string text, float delta)
        {
            Button button = new(() => DeltaRequested?.Invoke(delta)) { text = text, tooltip = text == "MIN" ? "Set to minimum" : "Set to maximum" };
            button.AddToClassList("numeric-stepper__button");
            button.AddToClassList("numeric-stepper__limit");
            button.AddToClassList("font-terminal");
            return button;
        }
    }
}
