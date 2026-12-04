using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// One of a body's replicated streams as the render clock sees it: the ticks it holds data for.
    /// </summary>
    public interface IBodyTimelineStream
    {
        /// <summary>How many ticks of data it holds; 0 means it has nothing to show.</summary>
        int Count { get; }

        uint OldestTick { get; }

        uint NewestTick { get; }

        /// <summary>True once after the stream started a new timeline (a new collapse, or closed): the clock may restart.</summary>
        bool TakeRestart();
    }

    /// <summary>
    /// A body's one render clock on a peer that doesn't produce its state: the tick every stream of that body is shown at, a
    /// fixed <see cref="DelayTicks"/> behind the newest data any of them holds (Documents/architecture/
    /// 2026-12_body-network-state.md Decision 2). Each stream samples its own data at <see cref="RenderTick"/>, so the
    /// ragdoll pose, the root, the aim and the events can't be shown from different ticks. Pure C#, so EditMode tests drive
    /// it (<c>RagdollPoseSyncTests</c>, <c>BodyTimelineTests</c>).
    /// </summary>
    public sealed class BodyRenderClock
    {
        /// <summary>How far behind the newest data the body is shown, in ticks: room for one lost or late packet.</summary>
        public const float DelayTicks = 2f;

        /// <summary>
        /// The server's delay for a body an owner moves. One tick shorter than a watcher's, so an event it stamps with the tick
        /// it shows the body at (<c>BodyTimeline.ServerBodyTick</c>) reaches a watcher a tick before its clock does.
        /// </summary>
        public const float ServerDelayTicks = 1f;

        /// <summary>A clock this far from where it should be jumps there instead of speeding up or slowing down (ticks).</summary>
        public const float SnapTicks = 10f;

        /// <summary>A clock that starts afresh starts at most this far behind where it should be, and catches up (ticks).</summary>
        public const float StartLagTicks = 4f;

        /// <summary>How much faster or slower the clock runs per tick it is off, and at most (shares of real time).</summary>
        private const float CatchUpGain = 0.1f;
        private const float MaxCatchUp = 0.25f;

        private readonly List<IBodyTimelineStream> _streams = new();

        /// <summary>How far behind the newest data this clock shows the body (ticks); <see cref="DelayTicks"/> unless set.</summary>
        public float Delay { get; set; } = DelayTicks;

        private bool _running;
        private double _renderTick;

        /// <summary>The tick the body is shown at; meaningful once <see cref="Advance"/> has returned true.</summary>
        public double RenderTick => _renderTick;

        public void Add(IBodyTimelineStream stream) => _streams.Add(stream);

        /// <summary>
        /// Moves the clock on by <paramref name="deltaSeconds"/>: at real speed, a little faster or slower while it is off
        /// <see cref="DelayTicks"/> behind the newest data, and never past the newest. A stream that started a new timeline
        /// restarts the clock when no other stream holds data. False with nothing to show.
        /// </summary>
        public bool Advance(float deltaSeconds, float tickRate)
        {
            bool restart = false;
            bool any = false;
            uint oldest = uint.MaxValue;
            uint newest = 0;
            int holding = 0;
            foreach (IBodyTimelineStream stream in _streams)
            {
                restart |= stream.TakeRestart();
                if (stream.Count == 0)
                {
                    continue;
                }

                any = true;
                holding++;
                oldest = System.Math.Min(oldest, stream.OldestTick);
                newest = System.Math.Max(newest, stream.NewestTick);
            }

            if (restart && holding <= 1)
            {
                _running = false;
            }

            if (!any)
            {
                _running = false;
                return false;
            }

            double target = (double)newest - Delay;
            if (!_running)
            {
                _running = true;
                _renderTick = System.Math.Max(oldest, target - StartLagTicks);
            }
            else if (System.Math.Abs(target - _renderTick) > SnapTicks)
            {
                _renderTick = System.Math.Max(oldest, target);
            }
            else
            {
                float error = (float)(target - _renderTick);
                float speed = 1f + Mathf.Clamp(error * CatchUpGain, -MaxCatchUp, MaxCatchUp);
                _renderTick += deltaSeconds * tickRate * speed;
            }

            _renderTick = System.Math.Min(_renderTick, newest);
            return true;
        }
    }
}
