using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The snapshots a peer that doesn't simulate a ragdoll has received, and the render clock it shows them by: one tick,
    /// a fixed <see cref="DelayTicks"/> behind the newest data, interpolated as a whole (Documents/architecture/
    /// 2026-12_body-network-state.md Decision 2). Pure C#, so EditMode tests drive it (<c>RagdollPoseBufferTests</c>).
    /// </summary>
    public sealed class RagdollPoseBuffer
    {
        /// <summary>Half a second at 30 ticks a second: more than any delay worth showing.</summary>
        public const int Capacity = 16;

        /// <summary>How far behind the newest snapshot the body is shown, in ticks: room for one lost or late packet.</summary>
        public const float DelayTicks = 2f;

        /// <summary>A clock this far from where it should be jumps there instead of speeding up or slowing down (ticks).</summary>
        public const float SnapTicks = 10f;

        /// <summary>A new collapse starts at most this far behind where the clock wants to be, and catches up (ticks).</summary>
        public const float StartLagTicks = 4f;

        /// <summary>How much faster or slower the clock runs per tick it is off, and at most (shares of real time).</summary>
        private const float CatchUpGain = 0.1f;
        private const float MaxCatchUp = 0.25f;

        private readonly RagdollPoseSnapshot[] _slots;
        private int _count;
        private bool _hasCollapse;
        private byte _collapse;
        private bool _hasClosed;
        private byte _closed;
        private bool _clockRunning;
        private double _renderTick;

        public RagdollPoseBuffer(int boneCount)
        {
            BoneCount = boneCount;
            _slots = new RagdollPoseSnapshot[Capacity];
            for (int i = 0; i < Capacity; i++)
            {
                _slots[i] = RagdollPoseSnapshot.WithBones(boneCount);
            }
        }

        public int BoneCount { get; }

        public int Count => _count;

        /// <summary>The tick the body is shown at; meaningful once <see cref="Advance"/> has run with data.</summary>
        public double RenderTick => _renderTick;

        public uint OldestTick => _slots[0].Tick;

        public uint NewestTick => _slots[_count - 1].Tick;

        /// <summary>
        /// Keeps <paramref name="snapshot"/> in tick order. Ignores one for the wrong rig, from the collapse last closed, a tick
        /// already held, or older than everything held when full. One from a different collapse than the held ones starts over.
        /// </summary>
        public bool Add(in RagdollPoseSnapshot snapshot)
        {
            if (snapshot.BoneCount != BoneCount || (_hasClosed && snapshot.Collapse == _closed))
            {
                return false;
            }

            if (!_hasCollapse || snapshot.Collapse != _collapse)
            {
                _count = 0;
                _clockRunning = false;
                _collapse = snapshot.Collapse;
                _hasCollapse = true;
            }

            int index = _count;
            while (index > 0 && _slots[index - 1].Tick > snapshot.Tick)
            {
                index--;
            }

            if (index > 0 && _slots[index - 1].Tick == snapshot.Tick)
            {
                return false;
            }

            if (_count == Capacity)
            {
                if (index == 0)
                {
                    return false;
                }

                // Drop the oldest, keeping the arrays: rotate slot 0 to where the new one goes.
                RagdollPoseSnapshot recycled = _slots[0];
                System.Array.Copy(_slots, 1, _slots, 0, Capacity - 1);
                _count--;
                index--;
                _slots[_count] = recycled;
            }

            RagdollPoseSnapshot slot = _slots[_count];
            for (int i = _count; i > index; i--)
            {
                _slots[i] = _slots[i - 1];
            }

            slot.CopyFrom(snapshot);
            _slots[index] = slot;
            _count++;
            return true;
        }

        /// <summary>
        /// The ragdoll ended here: forget what is held, and ignore anything more from this collapse (late packets from it).
        /// </summary>
        public void Close()
        {
            if (_hasCollapse)
            {
                _closed = _collapse;
                _hasClosed = true;
            }

            _hasCollapse = false;
            _count = 0;
            _clockRunning = false;
        }

        /// <summary>
        /// The body changed hands: its new owner numbers its collapses from the start again, so the one last closed may be the
        /// new owner's next. Keeps what is held.
        /// </summary>
        public void ForgetClosed() => _hasClosed = false;

        /// <summary>
        /// Moves the render clock on by <paramref name="deltaSeconds"/>: at real speed, a little faster or slower while it is
        /// off <see cref="DelayTicks"/> behind the newest snapshot, and never past the newest. False with nothing to show.
        /// </summary>
        public bool Advance(float deltaSeconds, float tickRate)
        {
            if (_count == 0)
            {
                return false;
            }

            double target = (double)NewestTick - DelayTicks;
            if (!_clockRunning)
            {
                _clockRunning = true;
                _renderTick = System.Math.Max(OldestTick, target - StartLagTicks);
            }
            else if (System.Math.Abs(target - _renderTick) > SnapTicks)
            {
                _renderTick = System.Math.Max(OldestTick, target);
            }
            else
            {
                float error = (float)(target - _renderTick);
                float speed = 1f + Mathf.Clamp(error * CatchUpGain, -MaxCatchUp, MaxCatchUp);
                _renderTick += deltaSeconds * tickRate * speed;
            }

            _renderTick = System.Math.Min(_renderTick, NewestTick);
            return true;
        }

        /// <summary>
        /// The pose at <paramref name="tick"/>, interpolated between the snapshots either side of it, or the nearest end
        /// outside them. <paramref name="into"/> needs <see cref="BoneCount"/> bones. False with nothing held.
        /// </summary>
        public bool Sample(double tick, ref RagdollPoseSnapshot into)
        {
            if (_count == 0 || into.BoneCount != BoneCount)
            {
                return false;
            }

            if (tick <= OldestTick)
            {
                into.CopyFrom(_slots[0]);
                return true;
            }

            if (tick >= NewestTick)
            {
                into.CopyFrom(_slots[_count - 1]);
                return true;
            }

            int after = 1;
            while (_slots[after].Tick < tick)
            {
                after++;
            }

            RagdollPoseSnapshot from = _slots[after - 1];
            RagdollPoseSnapshot to = _slots[after];
            float t = (float)((tick - from.Tick) / (to.Tick - from.Tick));
            RagdollPoseSnapshot.Lerp(from, to, t, ref into);
            into.Tick = (uint)System.Math.Floor(tick);
            return true;
        }

        /// <summary>
        /// The newest snapshot held, for a late joiner. Its bone array is the buffer's own: send or copy it at once, before the
        /// next <see cref="Add"/>. False with nothing held.
        /// </summary>
        public bool TryGetNewest(out RagdollPoseSnapshot newest)
        {
            newest = _count > 0 ? _slots[_count - 1] : default;
            return _count > 0;
        }
    }
}
