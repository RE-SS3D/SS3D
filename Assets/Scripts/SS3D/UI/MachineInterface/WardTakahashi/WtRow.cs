using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.WardTakahashi
{
    /// <summary>One line of a table: what it is on the left, then what is added to it, in columns shared by every row.</summary>
    public class WtRow : VisualElement
    {
        public WtRow(string icon, string text)
        {
            AddToClassList("wt-row");
            VisualElement label = WtParts.Box("wt-row__label", WtParts.LineClass);
            label.Add(WtParts.Icon(icon));
            label.Add(WtParts.Text(text));
            Add(label);
        }
    }
}
