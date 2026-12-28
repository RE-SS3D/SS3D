using UnityEngine;

namespace SS3D.Systems.Shuttles
{
    /// <summary>
    /// The poses a peer holds of one grid, by server tick, for its render clock (<see cref="GridClock"/>) to show
    /// between. Velocities aren't sent: they are the difference between the two poses around the tick. Pure C#.
    /// </summary>
    public sealed class GridTrack
    {
        public const int Capacity = 32;

        /// <summary>
        /// Poses come in bursts, when the server's frame or the network is slow. A grid goes straight on past the newest for
        /// this long (ticks), rather than stop and jump: a hull is heavy, so where it then turns out to be is centimetres off.
        /// </summary>
        public const float MaxAheadTicks = 5f;

        private readonly uint[] _ticks = new uint[Capacity];
        private readonly GridFrame[] _frames = new GridFrame[Capacity];

        public int Count { get; private set; }

        public uint OldestTick => _ticks[0];

        public uint NewestTick => _ticks[Count - 1];

        public void Clear() => Count = 0;

        /// <summary>Keeps <paramref name="frame"/> in tick order. One already held, or older than all of a full track, is ignored.</summary>
        public void Add(uint tick, in GridFrame frame)
        {
            int index = Count;
            while (index > 0 && _ticks[index - 1] > tick)
            {
                index--;
            }

            if (index > 0 && _ticks[index - 1] == tick)
            {
                return;
            }

            if (Count == Capacity)
            {
                if (index == 0)
                {
                    return;
                }

                System.Array.Copy(_ticks, 1, _ticks, 0, Capacity - 1);
                System.Array.Copy(_frames, 1, _frames, 0, Capacity - 1);
                Count--;
                index--;
            }

            System.Array.Copy(_ticks, index, _ticks, index + 1, Count - index);
            System.Array.Copy(_frames, index, _frames, index + 1, Count - index);
            _ticks[index] = tick;
            _frames[index] = frame;
            Count++;
        }

        /// <summary>The frame at <paramref name="tick"/>: the oldest before what is held, and on from the newest after it (<see cref="MaxAheadTicks"/>). False with nothing held.</summary>
        public bool Sample(double tick, float tickSeconds, out GridFrame frame)
        {
            frame = default;
            if (Count == 0)
            {
                return false;
            }

            if (Count == 1)
            {
                frame = _frames[0];
                return true;
            }

            int after = 1;
            while (after < Count - 1 && _ticks[after] < tick)
            {
                after++;
            }

            uint from = _ticks[after - 1];
            uint span = _ticks[after] - from;
            float share = Mathf.Clamp((float)((tick - from) / span), 0f, 1f + (MaxAheadTicks / span));
            frame = GridFrame.Between(_frames[after - 1], _frames[after], share, span * tickSeconds);
            return true;
        }
    }
}
