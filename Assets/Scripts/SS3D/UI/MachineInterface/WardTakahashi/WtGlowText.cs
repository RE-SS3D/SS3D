using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.WardTakahashi
{
    /// <summary>
    /// Text that glows, for what is live. The glow is a blurred copy behind it: a text shadow can only spread as far as
    /// the font atlas's padding, a pixel or two at these sizes.
    /// </summary>
    public sealed class WtGlowText : VisualElement
    {
        /// <summary>The blurred copy.</summary>
        public const string GlowClass = "wt-glow";

        private readonly Label _glow = WtParts.Text(string.Empty, GlowClass, WtParts.TitleClass, WtParts.LineClass);
        private readonly Label _text = WtParts.Text(string.Empty, WtParts.TitleClass, WtParts.LineClass);

        public WtGlowText(string className)
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("wt-glow-text");
            AddToClassList(className);
            Add(_glow);
            Add(_text);
        }

        public string Text
        {
            get => _text.text;
            set
            {
                _glow.text = value;
                _text.text = value;
            }
        }
    }
}
