using SS3D.Systems.Atmospherics.Visualization;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The wind a remote owner's step follows, as the owner felt it. The owner runs about a quarter second ahead of the server
    /// (its queued inputs) but reads its wind from the atlas the server sent, so a draught starts later in its timeline than
    /// in the server's. The server pushed inputs the owner had run in still air, and the owner's replay pushed every replayed
    /// tick with its newest atlas, so the first reconcile in a draught threw it up to 70 cm (mppm:wind-door, 2026-12-14).
    /// Now the server follows the wind it held at the input's <see cref="BodyMoveReplicate.SeenTick"/>, and the owner replays
    /// each tick with the target it felt when it first stepped it. Both rings are per body.
    /// </summary>
    public sealed class BodyWindSeen
    {
        /// <summary>Ticks kept, and the most the server looks back: an owner claiming an older seen tick can't delay its wind further.</summary>
        public const int Ticks = 16;

        private readonly Vector3[] _targets = new Vector3[Ticks];
        private readonly uint[] _stamps = new uint[Ticks];

        /// <summary>
        /// Owner: the target it felt at <paramref name="tick"/> when replaying it, else a fresh one from its atlas (or
        /// <paramref name="held"/> where the atlas has no data), recorded for the replays to come.
        /// </summary>
        public Vector3 OwnerTarget(uint tick, bool replayed, Vector3 position, Vector3 held, bool anchored)
        {
            if (replayed && TryGet(tick, out Vector3 felt))
            {
                return felt;
            }

            Vector3 target = AtmosAtlasWind.TrySampleAt(position, out Vector3 sampled) ? BodyWind.TargetFrom(sampled, anchored) : held;
            Record(tick, target);
            return target;
        }

        /// <summary>
        /// Server: records <paramref name="current"/> at <paramref name="tick"/> and returns the target it held at
        /// <paramref name="seenTick"/>, at most <see cref="Ticks"/> back; the oldest kept if that tick wasn't stepped.
        /// </summary>
        public Vector3 ServerTarget(uint tick, uint seenTick, Vector3 current)
        {
            Record(tick, current);
            uint from = tick - seenTick >= Ticks ? tick - (Ticks - 1) : seenTick;
            for (uint t = from; t <= tick; t++)
            {
                if (TryGet(t, out Vector3 held))
                {
                    return held;
                }
            }

            return current;
        }

        private void Record(uint tick, Vector3 target)
        {
            int slot = (int)(tick % Ticks);
            _stamps[slot] = tick;
            _targets[slot] = target;
        }

        private bool TryGet(uint tick, out Vector3 target)
        {
            int slot = (int)(tick % Ticks);
            target = _targets[slot];
            return _stamps[slot] == tick && tick != 0;
        }
    }
}
