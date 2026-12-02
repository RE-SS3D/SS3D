using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// What the body's producer means it to do at one tick, sent every tick while it changes (Documents/architecture/
    /// 2026-12_body-network-state.md Phase 2, S3): the aim, the body-local gait velocity and the movement input
    /// (<c>MovementIntentCode</c>).
    /// </summary>
    public struct BodyMotionSample
    {
        public uint Tick;
        public float AimYaw;
        public float AimPitch;
        public float VelX;
        public float VelZ;
        public ushort Intent;

        /// <summary>Whether a watcher would see a difference from <paramref name="other"/>: worth a send.</summary>
        public bool Differs(in BodyMotionSample other) =>
            Intent != other.Intent
            || Mathf.Abs(Mathf.DeltaAngle(AimYaw, other.AimYaw)) >= 0.1f
            || Mathf.Abs(AimPitch - other.AimPitch) >= 0.1f
            || Mathf.Abs(VelX - other.VelX) >= 0.01f
            || Mathf.Abs(VelZ - other.VelZ) >= 0.01f;

        /// <summary>Between <paramref name="from"/> and <paramref name="to"/>; the input steps, held until the later sample's tick.</summary>
        public static BodyMotionSample Lerp(in BodyMotionSample from, in BodyMotionSample to, float t) => new()
        {
            Tick = from.Tick,
            AimYaw = Mathf.LerpAngle(from.AimYaw, to.AimYaw, t),
            AimPitch = Mathf.Lerp(from.AimPitch, to.AimPitch, t),
            VelX = Mathf.Lerp(from.VelX, to.VelX, t),
            VelZ = Mathf.Lerp(from.VelZ, to.VelZ, t),
            Intent = t >= 1f ? to.Intent : from.Intent,
        };
    }

    /// <summary>
    /// The motion samples a watcher has received, sampled at the body's render tick (<see cref="BodyRenderClock"/>). Pure C#,
    /// so EditMode tests drive it (<c>BodyMotionBufferTests</c>).
    /// </summary>
    public sealed class BodyMotionBuffer : IBodyTimelineStream
    {
        public const int Capacity = 32;

        private readonly BodyMotionSample[] _samples = new BodyMotionSample[Capacity];
        private int _count;

        public int Count => _count;

        public uint OldestTick => _samples[0].Tick;

        public uint NewestTick => _samples[_count - 1].Tick;

        public bool TakeRestart() => false;

        /// <summary>Keeps <paramref name="sample"/> in tick order; ignores a tick already held, or older than all when full.</summary>
        public bool Add(in BodyMotionSample sample)
        {
            int index = _count;
            while (index > 0 && _samples[index - 1].Tick > sample.Tick)
            {
                index--;
            }

            if (index > 0 && _samples[index - 1].Tick == sample.Tick)
            {
                return false;
            }

            if (_count == Capacity)
            {
                if (index == 0)
                {
                    return false;
                }

                System.Array.Copy(_samples, 1, _samples, 0, Capacity - 1);
                _count--;
                index--;
            }

            System.Array.Copy(_samples, index, _samples, index + 1, _count - index);
            _samples[index] = sample;
            _count++;
            return true;
        }

        /// <summary>The motion at <paramref name="tick"/>, or the nearest end outside what is held. False with nothing held.</summary>
        public bool Sample(double tick, out BodyMotionSample sample)
        {
            sample = default;
            if (_count == 0)
            {
                return false;
            }

            if (tick <= OldestTick)
            {
                sample = _samples[0];
                return true;
            }

            if (tick >= NewestTick)
            {
                sample = _samples[_count - 1];
                return true;
            }

            int after = 1;
            while (_samples[after].Tick < tick)
            {
                after++;
            }

            BodyMotionSample from = _samples[after - 1];
            BodyMotionSample to = _samples[after];
            sample = BodyMotionSample.Lerp(from, to, (float)((tick - from.Tick) / (to.Tick - from.Tick)));
            return true;
        }
    }

    /// <summary>
    /// Server: how far behind its own the owner's ticks run, so an owner's stream can join the server's timeline. The offset
    /// is the smallest of the last <see cref="Window"/> packets' (the quickest one's), so a slow packet doesn't move the
    /// others, and the owner's tick drifting (FishNet adjusts it) moves the offset with it. Pure C#.
    /// </summary>
    public sealed class OwnerTickOffset
    {
        public const int Window = 16;

        private readonly long[] _offsets = new long[Window];
        private int _count;

        public void Reset() => _count = 0;

        /// <summary><paramref name="ownerTick"/>, heard at the server's <paramref name="serverTick"/>, on the server's ticks.</summary>
        public uint ToServerTick(uint ownerTick, uint serverTick)
        {
            _offsets[_count++ % Window] = (long)serverTick - ownerTick;
            long offset = long.MaxValue;
            for (int i = 0; i < System.Math.Min(_count, Window); i++)
            {
                offset = System.Math.Min(offset, _offsets[i]);
            }

            return (uint)(ownerTick + offset);
        }
    }
}
