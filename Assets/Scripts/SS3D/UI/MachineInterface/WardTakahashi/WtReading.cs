using SS3D.UI.MachineInterface.Components;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.WardTakahashi
{
    /// <summary>
    /// A boxed reading. The unit has a column of its own, so stacked readings end their digits on one line.
    /// </summary>
    public sealed class WtReading : VisualElement
    {
        private readonly WtLiveNumber _number = new("wt-reading__number");

        public WtReading(string unit)
        {
            AddToClassList("wt-reading");
            Add(_number);
            Add(WtParts.Text(unit, "wt-reading__unit", WtParts.LineClass));
        }

        public void Set(string number, StatusTone tone)
        {
            _number.Set(number);
            WtParts.ApplyTone(this, tone);
        }
    }
}
