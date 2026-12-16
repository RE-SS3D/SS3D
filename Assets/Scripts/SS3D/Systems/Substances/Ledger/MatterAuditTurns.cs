using System.Collections.Generic;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// When each stage is audited: once an interval each, and no two within a gap of each other, so the stages of one matter
    /// tick don't stack their censuses in a frame and the first of them doesn't take every turn (Decision 99).
    /// </summary>
    public sealed class MatterAuditTurns
    {
        private const float GapSeconds = 1f;

        private readonly float _interval;
        private readonly Dictionary<string, float> _last = new();
        private float _lastAny = float.NegativeInfinity;

        public MatterAuditTurns(float interval)
        {
            _interval = interval;
        }

        public bool IsDue(string stage, float now) =>
            now >= _lastAny + GapSeconds && (!_last.TryGetValue(stage, out float last) || now >= last + _interval);

        public void Taken(string stage, float now)
        {
            _last[stage] = now;
            _lastAny = now;
        }
    }
}
