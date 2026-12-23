using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.WardTakahashi
{
    /// <summary>A number that changes: the old one lingers behind the new, as slow phosphor does.</summary>
    public sealed class WtLiveNumber : VisualElement
    {
        private const float LingerSeconds = 1.1f;
        private const float LingerOpacity = 0.6f;

        private readonly Label _ghost;
        private readonly WtGlowText _number = new("wt-number__text");
        private readonly IVisualElementScheduledItem _fade;
        private float _changedAt;

        public WtLiveNumber(string className)
        {
            AddToClassList("wt-number");
            AddToClassList(className);
            _ghost = WtParts.Text(string.Empty, "wt-number__ghost", WtParts.TitleClass);
            Add(_ghost);
            Add(_number);
            _fade = schedule.Execute(Fade).Every(33);
            _fade.Pause();
        }

        public void Set(string text)
        {
            if (_number.Text == text)
            {
                return;
            }

            _ghost.text = _number.Text;
            _number.Text = text;
            _changedAt = Time.realtimeSinceStartup;
            _fade.Resume();
            Fade();
        }

        private void Fade()
        {
            float left = 1f - ((Time.realtimeSinceStartup - _changedAt) / LingerSeconds);
            _ghost.style.opacity = Mathf.Max(0f, left * left * LingerOpacity);
            if (left <= 0f)
            {
                _ghost.text = string.Empty;
                _fade.Pause();
            }
        }
    }
}
