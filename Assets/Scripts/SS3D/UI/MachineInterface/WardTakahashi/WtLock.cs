using System;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.WardTakahashi
{
    /// <summary>
    /// The lock as one line above the controls, as /tg/'s InterfaceLockNoticeBox: loud while locked, quiet once open.
    /// </summary>
    public sealed class WtLock : VisualElement
    {
        /// <summary>The button: it locks an open machine and swipes the ID at a locked one.</summary>
        public event Action Pressed;

        private readonly VisualElement _icon = WtParts.Icon("lock");
        private readonly Label _text = WtParts.Text(string.Empty, "wt-lock__text", WtParts.TitleClass, WtParts.LineClass);
        private readonly Button _button;
        private readonly Label _buttonText;
        private readonly VisualElement _buttonIcon;
        private string _iconName = "lock";
        private string _buttonIconName = "card";

        public WtLock()
        {
            AddToClassList("wt-lock");
            _icon.AddToClassList(WtParts.LineClass);
            (_button, _buttonText) = WtParts.IconButton(_buttonIconName, string.Empty, "wt-lock__button", () => Pressed?.Invoke());
            _buttonIcon = _button.Q(className: "wt-icon");
            Add(_icon);
            Add(_text);
            Add(_button);
        }

        public void Set(string clearance, bool granted, bool scanning, bool denied)
        {
            // Refused while open: someone without access tried to lock it.
            bool refused = denied && !scanning;
            EnableInClassList("wt-lock--open", granted && !refused);
            EnableInClassList("wt-danger", refused);
            WtParts.SetIcon(_icon, ref _iconName, refused ? "danger" : granted ? "unlock" : scanning ? "card" : "lock");
            WtParts.SetIcon(_buttonIcon, ref _buttonIconName, granted ? "lock" : "card");
            _text.text = granted ? refused ? "UNLOCKED: CLEARANCE DENIED" : "UNLOCKED" : scanning ? "READING ID..." : refused ? "CLEARANCE DENIED" : "LOCKED: " + clearance;
            _buttonText.text = granted ? "LOCK" : scanning ? "WAIT" : "SWIPE ID CARD";
            _button.SetEnabled(granted || !scanning);
        }
    }
}
