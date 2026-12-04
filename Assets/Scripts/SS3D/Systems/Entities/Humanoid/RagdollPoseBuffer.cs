using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The snapshots a peer that doesn't simulate a ragdoll has received, sampled as a whole at the body's render tick
    /// (<see cref="BodyRenderClock"/>; Documents/architecture/2026-12_body-network-state.md Decision 2). Pure C#, so EditMode
    /// tests drive it (<c>RagdollPoseSyncTests</c>).
    /// </summary>
    public sealed class RagdollPoseBuffer : IBodyTimelineStream
    {
        /// <summary>Half a second at 30 ticks a second: more than any delay worth showing.</summary>
        public const int Capacity = 16;

        private readonly RagdollPoseSnapshot[] _slots;
        private int _count;
        private bool _hasCollapse;
        private byte _collapse;
        private bool _hasClosed;
        private byte _closed;
        private bool _restart;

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

        public uint OldestTick => _slots[0].Tick;

        public uint NewestTick => _slots[_count - 1].Tick;

        /// <summary>
        /// Keeps <paramref name="snapshot"/> in tick order. Ignores one for the wrong rig, from the collapse last closed, or older
        /// than everything held when full; one on a tick already held replaces it (see <see cref="OwnerTickOffset"/>). One from a different collapse than the held ones starts over.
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
                _restart = true;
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
                _slots[index - 1].CopyFrom(snapshot);
                return true;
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
            _restart = true;
        }

        /// <summary>
        /// The body changed hands: its new owner numbers its collapses from the start again, so the one last closed may be the
        /// new owner's next. Keeps what is held.
        /// </summary>
        public void ForgetClosed() => _hasClosed = false;

        public bool TakeRestart()
        {
            bool restart = _restart;
            _restart = false;
            return restart;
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
