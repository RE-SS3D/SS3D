using SS3D.Interactions.Interfaces;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Interactions.UI
{
    /// <summary>
    /// One petal on the radial wheel: its icon over its name, centred on the petal's spot on the band.
    /// Can represent either a leaf <see cref="IInteraction"/> or a navigable submenu category node.
    /// It draws only; the wheel works out which slice a point means (<see cref="RadialWheelRules.VerbAt"/>)
    /// and handles clicks.
    /// </summary>
    [UxmlElement]
    public partial class RadialInteractionPetal : VisualElement
    {
        private const string CategoryClass = "radial-interaction-petal--category";
        private const string PreviewIconClass = "radial-interaction-petal__icon--preview";

        private readonly VisualElement _icon;
        private readonly VisualElement _submenuIndicator;
        private readonly Label _label;

        public RadialInteractionPetal()
        {
            AddToClassList("radial-interaction-petal");
            pickingMode = PickingMode.Ignore;

            _icon = new VisualElement();
            _icon.AddToClassList("radial-interaction-petal__icon");
            _icon.pickingMode = PickingMode.Ignore;

            _submenuIndicator = new VisualElement();
            _submenuIndicator.AddToClassList("radial-interaction-petal__submenu");
            _submenuIndicator.pickingMode = PickingMode.Ignore;
            _submenuIndicator.style.display = DisplayStyle.None;

            _label = new Label();
            _label.AddToClassList("radial-interaction-petal__label");
            _label.pickingMode = PickingMode.Ignore;

            Add(_icon);
            Add(_submenuIndicator);
            Add(_label);
        }

        public RadialMenuNode Node { get; private set; }

        public IInteraction Interaction => Node?.Interaction;

        public bool IsCategory => Node != null && Node.IsCategory;

        /// <summary>Puts a radial tree node (leaf interaction or category) on this petal and shows it.</summary>
        public void SetNode(RadialMenuNode node, Sprite fallbackIcon = null)
        {
            Node = node;
            Sprite icon = node?.Icon != null ? node.Icon : fallbackIcon;
            bool isCategory = node != null && node.IsCategory;
            bool isPreview = node != null && node.IsPreviewIcon && node.Icon != null;

            _icon.style.backgroundImage = icon != null ? new StyleBackground(icon) : StyleKeyword.None;
            _icon.EnableInClassList(PreviewIconClass, isPreview);
            EnableInClassList(CategoryClass, isCategory);
            _submenuIndicator.style.display = isCategory ? DisplayStyle.Flex : DisplayStyle.None;

            _label.text = node?.Label ?? string.Empty;
            style.display = DisplayStyle.Flex;
        }

        /// <summary>Puts a single leaf verb on this petal and shows it.</summary>
        public void SetInteraction(IInteraction interaction, Sprite icon, string label) =>
            SetNode(RadialMenuNode.Leaf(interaction, label, icon, isPreviewIcon: false, sourceIndex: 0));

        public void ResetPetal()
        {
            Node = null;
            _icon.style.backgroundImage = StyleKeyword.None;
            _icon.EnableInClassList(PreviewIconClass, false);
            EnableInClassList(CategoryClass, false);
            _submenuIndicator.style.display = DisplayStyle.None;
            _label.text = string.Empty;
            style.display = DisplayStyle.None;
        }
    }
}
