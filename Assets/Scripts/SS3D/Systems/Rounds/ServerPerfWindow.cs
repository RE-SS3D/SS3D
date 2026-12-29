using System;
using System.Collections.Generic;

namespace SS3D.Systems.Rounds
{
    /// <summary>
    /// One window of server frame times and network ticks, summarised for the per-minute <c>ServerPerf</c> line.
    /// Pure, so EditMode tests can feed it frames. A server slower than its tick rate shows up two ways: FishNet runs
    /// the missing ticks back to back in one frame (multi-tick frames: clients get updates in bursts, i.e. stutter), and
    /// once frame after frame needs more than <c>NetworkSessionSubSystem.ServerCatchUpTicks</c> it drops the rest (tick
    /// deficit: the simulation runs slow). 2026-12-05 playtest: ~27 fps against
    /// a 30 Hz tick.
    /// </summary>
    public sealed class ServerPerfWindow
    {
        /// <summary>A frame at least this long is a hitch: logged on its own and counted.</summary>
        public const double HitchMs = 100d;

        private readonly List<float> _frameMs = new();
        private double _seconds;
        private int _ticks;
        private int _frameTicks;
        private int _multiTickFrames;
        private int _maxTicksInFrame;

        public int Frames => _frameMs.Count;

        public void AddFrame(double deltaSeconds)
        {
            _frameMs.Add((float)(deltaSeconds * 1000d));
            _seconds += deltaSeconds;
            if (_frameTicks >= 2)
            {
                _multiTickFrames++;
            }

            _maxTicksInFrame = Math.Max(_maxTicksInFrame, _frameTicks);
            _frameTicks = 0;
        }

        /// <summary>A network tick ran; ticks before the next <see cref="AddFrame"/> belong to that frame.</summary>
        public void AddTick()
        {
            _ticks++;
            _frameTicks++;
        }

        public Summary Summarise(int tickRate)
        {
            if (_frameMs.Count == 0)
            {
                return default;
            }

            float[] sorted = _frameMs.ToArray();
            Array.Sort(sorted);
            int hitches = 0;
            foreach (float ms in sorted)
            {
                if (ms >= HitchMs)
                {
                    hitches++;
                }
            }

            int expectedTicks = (int)Math.Round(_seconds * tickRate);
            return new Summary
            {
                Seconds = _seconds,
                Fps = _frameMs.Count / Math.Max(_seconds, 1e-6),
                P95Ms = sorted[Math.Min(sorted.Length - 1, (int)Math.Ceiling(sorted.Length * 0.95) - 1)],
                MaxMs = sorted[sorted.Length - 1],
                Hitches = hitches,
                Ticks = _ticks,
                TickDeficit = Math.Max(0, expectedTicks - _ticks),
                MultiTickFrames = _multiTickFrames,
                MaxTicksInFrame = _maxTicksInFrame,
            };
        }

        public void Clear()
        {
            _frameMs.Clear();
            _seconds = 0d;
            _ticks = 0;
            _frameTicks = 0;
            _multiTickFrames = 0;
            _maxTicksInFrame = 0;
        }

        public struct Summary
        {
            public double Seconds;
            public double Fps;
            public float P95Ms;
            public float MaxMs;
            public int Hitches;
            public int Ticks;

            /// <summary>Ticks the window should have run at the tick rate but did not (dropped by an overloaded server).</summary>
            public int TickDeficit;

            /// <summary>Frames that ran two or more ticks back to back: clients got those updates in a burst.</summary>
            public int MultiTickFrames;

            public int MaxTicksInFrame;
        }
    }
}
