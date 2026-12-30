using System;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.WardTakahashi
{
    /// <summary>A button that is solid while what it says is in force, and dim while it isn't.</summary>
    public sealed class WtSwitch : Button
    {
        private readonly VisualElement _icon;
        private readonly Label _label;
        private string _iconName;

        public WtSwitch(string icon, string text, string className, Action clicked)
            : base(clicked)
        {
            _iconName = icon;
            _icon = WtParts.Icon(icon);
            _label = WtParts.Text(text);
            AddToClassList("wt-button");
            AddToClassList("wt-switch");
            AddToClassList(className);
            AddToClassList(WtParts.LineClass);
            Add(_icon);
            Add(_label);
        }

        public bool IsOn { get; private set; }

        public void Set(bool on)
        {
            IsOn = on;
            EnableInClassList("wt-switch--on", on);
        }

        public void Set(bool on, string icon, string text)
        {
            Set(on);
            WtParts.SetIcon(_icon, ref _iconName, icon);
            _label.text = text;
        }
    }
}
