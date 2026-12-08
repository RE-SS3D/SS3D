using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>The viewer's time scale, pause and single frame steps.</summary>
    internal sealed class ViewerClock
    {
        private static readonly float[] TimeScales = { 0.1f, 0.25f, 0.5f, 1f };

        private bool _stepFrame;
        private int _stepFrameStart;

        internal int TimeScaleIndex { get; private set; } = TimeScales.Length - 1;
        internal bool Paused { get; private set; }

        internal void TogglePause()
        {
            // A frame step still to come would freeze time at its end under a clock that has just been let run.
            _stepFrame = false;
            Paused = !Paused;
            Time.timeScale = Paused ? 0f : TimeScales[TimeScaleIndex];
        }

        /// <summary>Pauses or resumes, keeping the chosen time scale.</summary>
        internal void SetPaused(bool paused)
        {
            if (Paused != paused)
            {
                TogglePause();
            }
        }

        internal void StepFrame()
        {
            if (!Paused)
            {
                return;
            }

            Time.timeScale = TimeScales[TimeScaleIndex];
            _stepFrame = true;
            _stepFrameStart = Time.frameCount;
        }

        internal void SetTimeScaleIndex(int index)
        {
            TimeScaleIndex = Mathf.Clamp(index, 0, TimeScales.Length - 1);
            if (!Paused)
            {
                Time.timeScale = TimeScales[TimeScaleIndex];
            }
        }

        /// <summary>
        /// At the end of a frame: a stepped frame freezes time again. The step is the frame after the one that asked for it
        /// (a frame's time is fixed at its start), so a request made while that frame was updating is not cancelled by its own end.
        /// </summary>
        internal void EndFrame()
        {
            if (_stepFrame && Time.frameCount > _stepFrameStart)
            {
                _stepFrame = false;
                Time.timeScale = 0f;
            }
        }
    }
}
