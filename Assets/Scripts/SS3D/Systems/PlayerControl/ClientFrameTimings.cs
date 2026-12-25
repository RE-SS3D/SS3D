using System;
using UnityEngine;

namespace SS3D.Systems.PlayerControl
{
    /// <summary>
    /// Averages what the processor and the graphics card each spent per frame over one <c>ClientHealth</c> minute, so the
    /// line shows which of them limits a player. Unity measures it (<see cref="FrameTimingManager"/>), which in a release
    /// build needs Frame Timing Stats on in the Player Settings. The figures arrive a few frames late, and a driver
    /// without timestamp queries gives no graphics time at all.
    /// </summary>
    public sealed class ClientFrameTimings
    {
        private readonly FrameTiming[] _latest = new FrameTiming[1];
        private ulong _lastFrameStart;
        private double _mainMs;
        private double _waitMs;
        private double _renderMs;
        private double _gpuMs;
        private int _frames;
        private int _gpuFrames;

        /// <summary>Call once a frame: takes the newest frame Unity has finished timing, if it is a new one.</summary>
        public void Capture()
        {
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, _latest) == 0 || _latest[0].frameStartTimestamp == _lastFrameStart)
            {
                return;
            }

            _lastFrameStart = _latest[0].frameStartTimestamp;
            AddFrame(_latest[0]);
        }

        public void AddFrame(FrameTiming frame)
        {
            _frames++;
            _mainMs += frame.cpuMainThreadFrameTime;
            _waitMs += frame.cpuMainThreadPresentWaitTime;
            _renderMs += frame.cpuRenderThreadFrameTime;

            // Zero is "not measured": averaging it in would make the graphics card look faster than it is.
            if (frame.gpuFrameTime > 0d)
            {
                _gpuFrames++;
                _gpuMs += frame.gpuFrameTime;
            }
        }

        public Summary Summarise()
        {
            int frames = Math.Max(_frames, 1);
            return new Summary
            {
                MainThreadMs = (float)(_mainMs / frames),
                PresentWaitMs = (float)(_waitMs / frames),
                RenderThreadMs = (float)(_renderMs / frames),
                GpuMs = (float)(_gpuMs / Math.Max(_gpuFrames, 1)),
            };
        }

        public void Clear()
        {
            _mainMs = 0d;
            _waitMs = 0d;
            _renderMs = 0d;
            _gpuMs = 0d;
            _frames = 0;
            _gpuFrames = 0;
        }

        /// <summary>Average milliseconds per frame.</summary>
        public struct Summary
        {
            /// <summary>Work only: <see cref="PresentWaitMs"/> is not part of it.</summary>
            public float MainThreadMs;

            /// <summary>The main thread waiting to present: for the graphics card, vsync or the frame cap.</summary>
            public float PresentWaitMs;

            public float RenderThreadMs;

            /// <summary>0 when the driver measured no frame.</summary>
            public float GpuMs;
        }
    }
}
