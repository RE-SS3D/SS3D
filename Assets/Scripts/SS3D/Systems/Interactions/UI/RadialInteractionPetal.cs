using SS3D.Interactions.Interfaces;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Interactions.UI
{
    /// <summary>
    /// One verb on the radial wheel: its icon over its name, centred on the verb's spot on the band. It draws only; the wheel
    /// works out which verb a point means (<see cref="RadialWheelRules.VerbAt"/>, by angle) and takes the click, so a verb is
    /// its whole slice of the screen round the wheel and not the little box its icon sits in.
    /// </summary>
    [UxmlElement]
    public partial class RadialInteractionPetal : VisualElement
    {
        private readonly VisualElement _icon;
        private readonly Label _label;

        public RadialInteractionPetal()
        {
            AddToClassList("radial-interaction-petal");
            pickingMode = PickingMode.Ignore;

            _icon = new VisualElement();
            _icon.AddToClassList("radial-interaction-petal__icon");
            _icon.pickingMode = PickingMode.Ignore;

            _label = new Label();
            _label.AddToClassList("radial-interaction-petal__label");
            _label.pickingMode = PickingMode.Ignore;

            Add(_icon);
            Add(_label);
        }

        public IInteraction Interaction { get; private set; }

        /// <summary>Puts a verb on this petal and shows it.</summary>
        public void SetInteraction(IInteraction interaction, Sprite icon, string label)
        {
            Interaction = interaction;
            _icon.style.backgroundImage = icon != null ? new StyleBackground(icon) : StyleKeyword.None;
            _label.text = label ?? string.Empty;
            style.display = DisplayStyle.Flex;
        }

        public void ResetPetal()
        {
            Interaction = null;
            _icon.style.backgroundImage = StyleKeyword.None;
            _label.text = string.Empty;
            style.display = DisplayStyle.None;
        }
    }
}
