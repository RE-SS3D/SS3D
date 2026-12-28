using System;
using System.Linq;
using SS3D.UI.MachineInterface.Components;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.WardTakahashi
{
    /// <summary>The short start-up each time the panel is opened. A click skips it.</summary>
    public sealed class WtBootScreen : VisualElement
    {
        /// <summary>The start-up is over and the terminal shows through.</summary>
        public event Action Finished;

        private const float Seconds = 0.4f;
        private const float FadeSeconds = 0.15f;

        private readonly Label[] _lines;
        private readonly WtSegmentBar _progress;
        private IVisualElementScheduledItem _tick;
        private float _startedAt = -1f;
        private bool _finished;

        public WtBootScreen(string system, params string[] checks)
        {
            AddToClassList("wt-boot");

            WtLogo logo = new();
            logo.AddToClassList("wt-boot__logo");
            Add(logo);

            Label brand = new("WARD-TAKAHASHI");
            brand.AddToClassList("wt-boot__brand");
            brand.AddToClassList(WtParts.TitleClass);
            Add(brand);

            string[] text = { system, "ROM CHECK .......... OK" };
            text = text.Concat(checks).ToArray();
            _lines = new Label[text.Length];
            for (int i = 0; i < text.Length; i++)
            {
                _lines[i] = new Label(text[i]);
                _lines[i].AddToClassList("wt-boot__line");
                Add(_lines[i]);
            }

            _progress = new WtSegmentBar();
            _progress.AddToClassList("wt-boot__bar");
            Add(_progress);

            RegisterCallback<PointerDownEvent>(_ => Close());
            RegisterCallback<AttachToPanelEvent>(_ => Play());
        }

        private void Play()
        {
            if (_startedAt >= 0f)
            {
                return;
            }

            _startedAt = Time.realtimeSinceStartup;
            _tick = schedule.Execute(Step).Every(30);
            Step();
        }

        private void Step()
        {
            float done = (Time.realtimeSinceStartup - _startedAt) / Seconds;
            for (int i = 0; i < _lines.Length; i++)
            {
                _lines[i].style.visibility = done > 0.1f + (i * 0.17f) ? Visibility.Visible : Visibility.Hidden;
            }

            _progress.Set(done / 0.85f, StatusTone.Success);
            if (done < 1f)
            {
                return;
            }

            Finish();
            float faded = (done - 1f) * Seconds / FadeSeconds;
            style.opacity = 1f - faded;
            if (faded >= 1f)
            {
                Close();
            }
        }

        private void Close()
        {
            _tick?.Pause();
            style.display = DisplayStyle.None;
            Finish();
        }

        // From here clicks are for the terminal, even through the last of the fade.
        private void Finish()
        {
            if (_finished)
            {
                return;
            }

            _finished = true;
            pickingMode = PickingMode.Ignore;
            Finished?.Invoke();
        }
    }
}
