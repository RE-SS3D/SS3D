using System;
using FishNet.Managing.Timing;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// A component's pre-tick, tick and post-tick handlers on the one <see cref="TimeManager"/> it subscribed them to. Off
    /// always leaves that source, even once the component's own <c>TimeManager</c> is gone: a handler left on a destroyed
    /// component throws inside FishNet's tick, which skips every later tick handler.
    /// </summary>
    public sealed class TickHandlers
    {
        private readonly Action _preTick;
        private readonly Action _tick;
        private readonly Action _postTick;
        private TimeManager _source;

        public TickHandlers(Action preTick, Action tick, Action postTick)
        {
            _preTick = preTick;
            _tick = tick;
            _postTick = postTick;
        }

        /// <summary>Moves the handlers to <paramref name="source"/>, or off with null. True when subscribed.</summary>
        public bool Set(TimeManager source)
        {
            if (_source != null)
            {
                _source.OnPreTick -= _preTick;
                _source.OnTick -= _tick;
                _source.OnPostTick -= _postTick;
            }

            _source = source;
            if (_source == null)
            {
                return false;
            }

            _source.OnPreTick += _preTick;
            _source.OnTick += _tick;
            _source.OnPostTick += _postTick;
            return true;
        }
    }
}
