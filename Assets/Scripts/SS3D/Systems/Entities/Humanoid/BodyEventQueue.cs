using System.Collections.Generic;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// A body's discrete changes received ahead of the render tick, each stamped with the tick it belongs to
    /// (Documents/architecture/2026-12_body-network-state.md Decision 3). They come reliably and in order, so they are
    /// taken in arrival order once the render tick reaches them. Pure C#, so EditMode tests drive it
    /// (<c>BodyEventQueueTests</c>).
    /// </summary>
    public sealed class BodyEventQueue<T>
    {
        private readonly Queue<(uint Tick, T Value)> _events = new();

        public int Count => _events.Count;

        public void Add(uint tick, T value) => _events.Enqueue((tick, value));

        /// <summary>The next event if the render tick has reached it; false otherwise. Never skips one to reach a later one.</summary>
        public bool TryTake(double renderTick, out T value)
        {
            if (_events.Count > 0 && _events.Peek().Tick <= renderTick)
            {
                value = _events.Dequeue().Value;
                return true;
            }

            value = default;
            return false;
        }

        /// <summary>The next event whatever its tick: for a peer with no clock to wait on.</summary>
        public bool TryTakeAny(out T value)
        {
            if (_events.Count > 0)
            {
                value = _events.Dequeue().Value;
                return true;
            }

            value = default;
            return false;
        }
    }

    /// <summary>
    /// The server's tick as a pure client last heard it, as a stream the render clock follows: what keeps the body's clock
    /// running while no stream of its own holds data (a standing body, until the root joins the timeline in S4). Only one
    /// tick, the newest, so it never restarts the clock.
    /// </summary>
    public sealed class ServerTickStream : IBodyTimelineStream
    {
        private uint _tick;

        /// <summary>The newest server tick heard; 0 for none (a server, or a client not connected yet).</summary>
        public void Hear(uint tick) => _tick = tick;

        public int Count => _tick > 0 ? 1 : 0;

        public uint OldestTick => _tick;

        public uint NewestTick => _tick;

        public bool TakeRestart() => false;
    }
}
