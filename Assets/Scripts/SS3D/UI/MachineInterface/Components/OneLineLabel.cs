using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Components
{
    /// <summary>
    /// A line of text that never wraps: while it is wider than this element it takes the next smaller size, and what is too long
    /// for the smallest ends in "…". The sizes are OneLineLabel.uss's; the layout gives this its width. (Unity's own
    /// <c>-unity-text-auto-size</c> does nothing with the standard text generator, tried in 6000.3.)
    /// </summary>
    [UxmlElement]
    public partial class OneLineLabel : VisualElement
    {
        private static readonly string[] Steps =
        {
            "one-line-label__text--note", "one-line-label__text--tag", "one-line-label__text--fine",
        };

        private readonly Label _label = new();
        private int _step;

        public OneLineLabel()
        {
            AddToClassList("one-line-label");
            _label.AddToClassList("one-line-label__text");
            Add(_label);

            // A smaller size changes the label's height too, so this runs until it fits, all before the frame is drawn.
            _label.RegisterCallback<GeometryChangedEvent>(_ => Fit());
        }

        [UxmlAttribute]
        public string Text
        {
            get => _label.text;
            set
            {
                if (_label.text == value)
                {
                    return;
                }

                _label.text = value;
                foreach (string step in Steps)
                {
                    _label.RemoveFromClassList(step);
                }

                _step = 0;
            }
        }

        private void Fit()
        {
            if (_step >= Steps.Length || string.IsNullOrEmpty(_label.text))
            {
                return;
            }

            // Measured, not laid out: the layout never makes the label wider than this element.
            float width = _label.MeasureTextSize(_label.text, 0f, MeasureMode.Undefined, 0f, MeasureMode.Undefined).x;
            if (width > contentRect.width)
            {
                _label.AddToClassList(Steps[_step]);
                _step++;
            }
        }
    }
}
