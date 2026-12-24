using FishNet.Serializing;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Where the body is and what its producer means it to do at one tick, sent every tick while it changes
    /// (Documents/architecture/systems/body-network.md Phase 2, S3 and S4): the root, the aim, the body-local gait
    /// velocity and the movement input (<c>MovementIntentCode</c>).
    /// </summary>
    public struct BodyMotionSample
    {
        /// <summary>A root that moved further than this between two samples was put there, not walked: it jumps (metres).</summary>
        public const float TeleportMetres = 1f;

        public uint Tick;
        public Vector3 RootPosition;
        public Quaternion RootRotation;
        public float AimYaw;
        public float AimPitch;
        public float VelX;
        public float VelZ;
        public ushort Intent;

        /// <summary>The moving grid the root, the aim and the intent are relative to (<see cref="BodyGridFrame"/>); 0 is the world.</summary>
        public ushort Grid;

        /// <summary>Whether a watcher would see a difference from <paramref name="other"/>: worth a send.</summary>
        public bool Differs(in BodyMotionSample other) =>
            Intent != other.Intent
            || Grid != other.Grid
            || (RootPosition - other.RootPosition).sqrMagnitude >= 1e-6f
            || Quaternion.Angle(RootRotation, other.RootRotation) >= 0.1f
            || Mathf.Abs(Mathf.DeltaAngle(AimYaw, other.AimYaw)) >= 0.1f
            || Mathf.Abs(AimPitch - other.AimPitch) >= 0.1f
            || Mathf.Abs(VelX - other.VelX) >= 0.01f
            || Mathf.Abs(VelZ - other.VelZ) >= 0.01f;

        /// <summary>
        /// Between <paramref name="from"/> and <paramref name="to"/>; the input steps, held until the later sample's tick, and so
        /// does a root that jumped (<see cref="TeleportMetres"/>). On another grid the two can't be compared: the earlier holds.
        /// </summary>
        public static BodyMotionSample Lerp(in BodyMotionSample from, in BodyMotionSample to, float t)
        {
            if (from.Grid != to.Grid)
            {
                BodyMotionSample held = t >= 1f ? to : from;
                held.Tick = from.Tick;
                return held;
            }

            bool jumped = (to.RootPosition - from.RootPosition).sqrMagnitude > TeleportMetres * TeleportMetres;
            float root = jumped ? (t >= 1f ? 1f : 0f) : t;
            return new BodyMotionSample
            {
                Tick = from.Tick,
                RootPosition = Vector3.Lerp(from.RootPosition, to.RootPosition, root),
                RootRotation = Quaternion.Slerp(from.RootRotation, to.RootRotation, root),
                AimYaw = Mathf.LerpAngle(from.AimYaw, to.AimYaw, t),
                AimPitch = Mathf.Lerp(from.AimPitch, to.AimPitch, t),
                VelX = Mathf.Lerp(from.VelX, to.VelX, t),
                VelZ = Mathf.Lerp(from.VelZ, to.VelZ, t),
                Intent = t >= 1f ? to.Intent : from.Intent,
                Grid = from.Grid,
            };
        }
    }

    /// <summary>
    /// What an owner sends of its motion (Phase 4, P4.7): a <see cref="BodyMotionSample"/> without the root, which the
    /// server's step owns.
    /// </summary>
    public struct BodyOwnerMotion
    {
        public uint Tick;
        public float AimYaw;
        public float AimPitch;
        public float VelX;
        public float VelZ;
        public ushort Intent;
        public ushort Grid;

        public static BodyOwnerMotion Of(in BodyMotionSample sample) => new()
        {
            Tick = sample.Tick, AimYaw = sample.AimYaw, AimPitch = sample.AimPitch, VelX = sample.VelX, VelZ = sample.VelZ,
            Intent = sample.Intent, Grid = sample.Grid,
        };

        /// <summary>As a sample; its root is left for the server's step to fill in.</summary>
        public readonly BodyMotionSample ToSample() => new()
        {
            Tick = Tick, RootRotation = Quaternion.identity, AimYaw = AimYaw, AimPitch = AimPitch, VelX = VelX, VelZ = VelZ,
            Intent = Intent, Grid = Grid,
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

        /// <summary>Forgets everything held: a new producer's ticks may not follow on from the last one's.</summary>
        public void Clear() => _count = 0;

        /// <summary>
        /// Keeps <paramref name="sample"/> in tick order; one on a tick already held replaces it (the server put two of the
        /// owner's on one tick, <see cref="OwnerTickOffset"/>, and this came later). Ignores one older than all when full.
        /// </summary>
        public bool Add(in BodyMotionSample sample)
        {
            int index = _count;
            while (index > 0 && _samples[index - 1].Tick > sample.Tick)
            {
                index--;
            }

            if (index > 0 && _samples[index - 1].Tick == sample.Tick)
            {
                _samples[index - 1] = sample;
                return true;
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
    /// others, and the owner's tick drifting (FishNet adjusts it) moves the offset with it. The owner sends its own ticks, so a
    /// mapped tick is held to between 0 and <see cref="OwnerTickOffset.MaxLeadTicks"/> past the server's: a far-future one
    /// would hold every watcher's events or clock behind it. Pure C#.
    /// </summary>
    public sealed class OwnerTickOffset
    {
        public const int Window = 16;

        /// <summary>How far a mapped tick may run ahead of the server's: one second at 30 ticks a second.</summary>
        public const uint MaxLeadTicks = 30;

        private readonly long[] _offsets = new long[Window];
        private int _count;

        public void Reset() => _count = 0;

        /// <summary>
        /// <paramref name="ownerTick"/>, heard at the server's <paramref name="serverTick"/>, on the server's ticks. When the
        /// offset shrinks, two owner ticks land on one server tick; receivers keep the later (<see cref="BodyMotionBuffer.Add"/>).
        /// </summary>
        public uint ToServerTick(uint ownerTick, uint serverTick)
        {
            _offsets[_count++ % Window] = (long)serverTick - ownerTick;
            TryMap(ownerTick, serverTick, out uint mapped);
            return mapped;
        }

        /// <summary>
        /// <paramref name="ownerTick"/> on the server's ticks at the offset learned so far, without learning from it; false
        /// before any, with <paramref name="mapped"/> the owner's tick as sent. Held to <paramref name="serverTick"/> plus
        /// <see cref="OwnerTickOffset.MaxLeadTicks"/> either way.
        /// </summary>
        public bool TryMap(uint ownerTick, uint serverTick, out uint mapped)
        {
            long tick = ownerTick;
            bool learned = _count > 0;
            if (learned)
            {
                long offset = long.MaxValue;
                for (int i = 0; i < System.Math.Min(_count, Window); i++)
                {
                    offset = System.Math.Min(offset, _offsets[i]);
                }

                tick += offset;
            }

            mapped = Bound(tick, serverTick);
            return learned;
        }

        /// <summary><paramref name="tick"/> held to between 0 and <see cref="OwnerTickOffset.MaxLeadTicks"/> past <paramref name="serverTick"/>.</summary>
        public static uint Bound(long tick, uint serverTick) =>
            (uint)System.Math.Clamp(tick, 0L, (long)serverTick + OwnerTickOffset.MaxLeadTicks);
    }

    /// <summary>
    /// FishNet serializers for <see cref="BodyMotionSample"/> (floats, with the root's rotation packed to 4 bytes, FishNet's
    /// smallest-three; about 40 bytes) and <see cref="BodyOwnerMotion"/> (24 bytes).
    /// </summary>
    public static class BodyMotionSampleSerializer
    {
        public static void WriteBodyMotionSample(this Writer writer, BodyMotionSample sample)
        {
            writer.WriteUInt32(sample.Tick);
            writer.WriteVector3(sample.RootPosition);
            writer.WriteQuaternion32(sample.RootRotation);
            writer.WriteSingle(sample.AimYaw);
            writer.WriteSingle(sample.AimPitch);
            writer.WriteSingle(sample.VelX);
            writer.WriteSingle(sample.VelZ);
            writer.WriteUInt16(sample.Intent);
            writer.WriteUInt16(sample.Grid);
        }

        public static void WriteBodyOwnerMotion(this Writer writer, BodyOwnerMotion motion)
        {
            writer.WriteUInt32(motion.Tick);
            writer.WriteSingle(motion.AimYaw);
            writer.WriteSingle(motion.AimPitch);
            writer.WriteSingle(motion.VelX);
            writer.WriteSingle(motion.VelZ);
            writer.WriteUInt16(motion.Intent);
            writer.WriteUInt16(motion.Grid);
        }

        public static BodyOwnerMotion ReadBodyOwnerMotion(this Reader reader) => new()
        {
            Tick = reader.ReadUInt32(),
            AimYaw = reader.ReadSingle(),
            AimPitch = reader.ReadSingle(),
            VelX = reader.ReadSingle(),
            VelZ = reader.ReadSingle(),
            Intent = reader.ReadUInt16(),
            Grid = reader.ReadUInt16(),
        };

        public static BodyMotionSample ReadBodyMotionSample(this Reader reader) => new()
        {
            Tick = reader.ReadUInt32(),
            RootPosition = reader.ReadVector3(),
            RootRotation = reader.ReadQuaternion32(),
            AimYaw = reader.ReadSingle(),
            AimPitch = reader.ReadSingle(),
            VelX = reader.ReadSingle(),
            VelZ = reader.ReadSingle(),
            Intent = reader.ReadUInt16(),
            Grid = reader.ReadUInt16(),
        };
    }
}
