using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>The viewer's time scale, pause and single frame steps.</summary>
    internal sealed class ViewerClock
    {
        private static readonly float[] TimeScales = { 0.1f, 0.25f, 0.5f, 1f };

        private bool _stepFrame;

        internal int TimeScaleIndex { get; private set; } = TimeScales.Length - 1;
        internal bool Paused { get; private set; }

        internal void TogglePause()
        {
            Paused = !Paused;
            Time.timeScale = Paused ? 0f : TimeScales[TimeScaleIndex];
        }

        internal void StepFrame()
        {
            if (!Paused)
            {
                return;
            }

            Time.timeScale = TimeScales[TimeScaleIndex];
            _stepFrame = true;
        }

        internal void SetTimeScaleIndex(int index)
        {
            TimeScaleIndex = Mathf.Clamp(index, 0, TimeScales.Length - 1);
            if (!Paused)
            {
                Time.timeScale = TimeScales[TimeScaleIndex];
            }
        }

        /// <summary>At the end of a frame: a stepped frame freezes time again.</summary>
        internal void EndFrame()
        {
            if (_stepFrame)
            {
                _stepFrame = false;
                Time.timeScale = 0f;
            }
        }
    }
}
