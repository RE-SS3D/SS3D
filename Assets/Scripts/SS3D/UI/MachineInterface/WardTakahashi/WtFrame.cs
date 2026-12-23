using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.WardTakahashi
{
    /// <summary>A double-line box, with a solid title bar when it has a name. What is added to it goes inside.</summary>
    public class WtFrame : VisualElement
    {
        private readonly VisualElement _inner;

        public WtFrame(string modifier, string icon = null, string title = null)
        {
            AddToClassList("wt-frame");
            AddToClassList(modifier);
            _inner = WtParts.Box("wt-frame__inner");
            hierarchy.Add(_inner);

            if (title != null)
            {
                VisualElement bar = WtParts.Box("wt-frame__title", WtParts.LineClass);
                bar.Add(WtParts.Icon(icon));
                bar.Add(WtParts.Text(title, WtParts.TitleClass));
                _inner.Add(bar);
            }
        }

        public override VisualElement contentContainer => _inner;
    }
}
