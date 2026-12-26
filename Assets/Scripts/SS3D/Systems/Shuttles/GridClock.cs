using System;
using UnityEngine;

namespace SS3D.Systems.Shuttles
{
    /// <summary>
    /// The tick a peer shows a moving grid at, a set delay behind the newest pose it holds. The newest pose comes a whole tick
    /// at a time, and in bursts, and a hull at 10 m/s shows every hurry and wait of a clock that chases it (a body's
    /// <c>BodyRenderClock</c> does). This one runs at real speed and leans only on how far off it has been over the last
    /// half second. Pure C#.
    /// </summary>
    public sealed class GridClock
    {
        /// <summary>Further off than this, it hurries: the poses came late, or the frame took long (ticks).</summary>
        private const float HurryTicks = 6f;

        /// <summary>Further off than this, it jumps (ticks).</summary>
        private const float SnapTicks = 10f;

        /// <summary>How long it averages how far off it is (seconds), and how much it leans on that (share of speed per tick).</summary>
        private const float AverageSeconds = 0.5f;
        private const float Gain = 0.03f;
        private const float HurryGain = 0.08f;

        /// <summary>The most it runs fast or slow while it catches up (share of real speed).</summary>
        public const float MaxLean = 0.25f;

        private readonly float _delay;
        private bool _running;
        private float _off;

        public GridClock(float delayTicks) => _delay = delayTicks;

        public double Tick { get; private set; }

        /// <summary>Moves on by a frame, never further past the newest pose than <see cref="GridTrack.MaxAheadTicks"/>. A grid at rest shows no jump, so then it just goes where it should be.</summary>
        public void Advance(float seconds, float tickRate, uint newest, bool atRest)
        {
            double target = (double)newest - _delay;
            double next = Tick + (seconds * tickRate);
            float off = (float)(target - next);
            if (!_running || Mathf.Abs(off) > SnapTicks || (atRest && Mathf.Abs(off) > 1f))
            {
                (_running, _off, Tick) = (true, 0f, target);
                return;
            }

            _off = Mathf.Lerp(_off, off, 1f - Mathf.Exp(-seconds / AverageSeconds));
            float lean = Mathf.Abs(off) > HurryTicks ? off * HurryGain : _off * Gain;
            Tick = Math.Min(next + (seconds * tickRate * Mathf.Clamp(lean, -MaxLean, MaxLean)), newest + GridTrack.MaxAheadTicks);
        }
    }
}
