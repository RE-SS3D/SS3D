using SS3D.Systems.Atmospherics;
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
    /// <para>
    /// Where the server holds the atlas it broadcast (<see cref="AtmosSentWind"/>), it reads that instead, as the owner had it
    /// at the seen tick and at the body's position now, so in a doorway's steep draught the two copies aren't pushed apart
    /// by a held sample from where the body stood a quarter second before (mppm:wind-door firelock, 2026-12-14).
    /// </para>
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
        /// Server: records <paramref name="current"/> at <paramref name="tick"/> and returns the target the owner read at
        /// <paramref name="position"/> from the atlas it had at <paramref name="seenTick"/> (at most <see cref="Ticks"/> back);
        /// without that atlas, the target held at the seen tick, or the oldest kept if that tick wasn't stepped. No
        /// <paramref name="position"/> (the host's own body, which reads the sim as it is) skips the atlas.
        /// </summary>
        public Vector3 ServerTarget(uint tick, uint seenTick, Vector3 current, Vector3? position, bool anchored)
        {
            Record(tick, current);
            uint from = tick - seenTick >= Ticks ? tick - (Ticks - 1) : seenTick;
            if (!AtmosWind.BodiesIgnoreWind && position.HasValue && AtmosSentWind.TrySampleAt(from, position.Value, out Vector3 sampled))
            {
                return BodyWind.TargetFrom(sampled, anchored);
            }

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
