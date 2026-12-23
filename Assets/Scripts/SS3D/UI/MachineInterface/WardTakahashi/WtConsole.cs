using System;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.WardTakahashi
{
    /// <summary>
    /// The lower part of the terminal, one size in every state: the ID prompt while locked, the input and output once a
    /// card is read.
    /// </summary>
    public sealed class WtConsole : VisualElement
    {
        public event Action SwipeRequested;

        public event Action LockRequested;

        /// <summary>The prompt and the controls have changed places.</summary>
        public event Action Swapped;

        private readonly WtFrame _prompt = new("wt-prompt");
        private readonly VisualElement _controls = new();
        private readonly VisualElement _promptIcon = WtParts.Icon("lock");
        private readonly Label _headline;
        private readonly Button _swipe;
        private readonly Label _swipeText;
        private string _iconName = "lock";
        private bool? _granted;

        public WtConsole()
        {
            AddToClassList("wt-console");

            _promptIcon.AddToClassList("wt-prompt__icon");
            _promptIcon.AddToClassList(WtParts.LineClass);
            _headline = WtParts.Text(string.Empty, "wt-prompt__headline", WtParts.TitleClass, WtParts.LineClass);
            (_swipe, _swipeText) = WtParts.IconButton("card", string.Empty, "wt-prompt__swipe", () => SwipeRequested?.Invoke());
            _prompt.Add(_promptIcon);
            _prompt.Add(_headline);
            _prompt.Add(_swipe);

            _controls.Add(Input);
            _controls.Add(Output);

            VisualElement footer = WtParts.Box("wt-footer");
            footer.Add(WtParts.Text("> ENGINEERING CLEARANCE ACCEPTED", "wt-dim", WtParts.LineClass));
            footer.Add(WtParts.IconButton("lock", "LOCK TERMINAL", "wt-footer__lock", () => LockRequested?.Invoke()).Button);
            _controls.Add(footer);

            Add(_prompt);
            Add(_controls);
        }

        public WtPort Input { get; } = new("in", "INPUT", new WtFlow("grid", "GRID", "cells", "UNIT"));

        public WtPort Output { get; } = new("out", "OUTPUT", new WtFlow("cells", "UNIT", "distro", "DISTRO"));

        public void SetAccess(bool granted, bool scanning, bool denied)
        {
            bool refused = denied && !scanning;
            _controls.style.display = granted ? DisplayStyle.Flex : DisplayStyle.None;
            _prompt.style.display = granted ? DisplayStyle.None : DisplayStyle.Flex;
            _prompt.EnableInClassList("wt-danger", refused);
            WtParts.SetIcon(_promptIcon, ref _iconName, scanning ? "card" : refused ? "danger" : "lock");

            _headline.text = scanning ? "READING ID..." : denied ? "CLEARANCE DENIED" : "ENGINEERING CLEARANCE REQUIRED";
            _swipeText.text = scanning ? "PLEASE WAIT" : "SWIPE ID CARD";
            _swipe.SetEnabled(!scanning);

            bool swapped = _granted.HasValue && _granted != granted;
            _granted = granted;
            if (swapped)
            {
                Swapped?.Invoke();
            }
        }
    }
}
