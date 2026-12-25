using System;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers
{
    /// <summary>
    /// Something on a screen that a tap or a click works. <see cref="ComputerTouch"/> or <see cref="ComputerMouse"/> finds it
    /// under the finger or the cursor.
    /// </summary>
    public class ComputerTap : VisualElement
    {
        public const string TouchedClass = "is-touched";

        private const long AskMs = 3000;

        private readonly Action _tapped;
        private Label _asks;
        private string _question;
        private string _name;

        public ComputerTap(Action tapped, params string[] classNames)
        {
            _tapped = tapped;
            AddToClassList("pda-tap");
            foreach (string className in classNames)
            {
                AddToClassList(className);
            }
        }

        /// <summary>The first tap was made and it waits for the second.</summary>
        public bool IsAsking => _asks != null && _asks.text == _question;

        /// <summary>The first tap only changes <paramref name="label"/> to <paramref name="question"/>; a second one soon after does it.</summary>
        public ComputerTap AskFirst(Label label, string question)
        {
            _asks = label;
            _question = question;
            _name = label.text;
            return this;
        }

        /// <summary>The mouse button went down on it, for the first or the second time in a row.</summary>
        public virtual void MouseDown(bool again)
        {
        }

        public virtual void Tap()
        {
            if (_asks == null || IsAsking)
            {
                if (_asks != null)
                {
                    _asks.text = _name;
                }

                _tapped?.Invoke();
                return;
            }

            _asks.text = _question;
            schedule.Execute(() => _asks.text = _name).StartingIn(AskMs);
        }
    }
}
