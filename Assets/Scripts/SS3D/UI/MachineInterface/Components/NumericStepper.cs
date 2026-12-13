using System;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Components
{
    /// <summary>
    /// − and + step a machine setting by one step (ten with Shift held); MIN and MAX ask for <see cref="LimitDelta"/>
    /// steps, which every server handler clamps to the setting's range, so one press runs it to the end.
    /// </summary>
    [UxmlElement]
    public partial class NumericStepper : VisualElement
    {
        /// <summary>Steps MIN and MAX ask for: past the end of every stepped range, small enough to stay finite.</summary>
        public const float LimitDelta = 100000f;

        /// <summary>Steps a click takes with Shift held.</summary>
        public const float ShiftSteps = 10f;

        public event Action<float> DeltaRequested;

        private readonly Label _hint;
        private readonly Label _value;
        private readonly Button _decButton;
        private readonly Button _incButton;
        private readonly Button _minButton;
        private readonly Button _maxButton;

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

            _incButton = new Button(() => DeltaRequested?.Invoke(ClickSteps())) { text = "+" };
            _incButton.AddToClassList("numeric-stepper__button");
            _incButton.AddToClassList("font-terminal");

            VisualElement controls = new();
            controls.AddToClassList("numeric-stepper__controls");
            controls.Add(_minButton);
            controls.Add(_decButton);
            controls.Add(_value);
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
            }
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
