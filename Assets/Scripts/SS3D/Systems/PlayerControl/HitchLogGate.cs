namespace SS3D.Systems.PlayerControl
{
    /// <summary>
    /// Rate-limits a hitch line to one per interval and makes that line describe the slowest hitch since the last one,
    /// not the first. 2026-12-10: a round start's 815 ms server frame came a moment after a 120 ms one, so the 120 ms
    /// frame got the line and the 815 ms one was only counted. Pure, so EditMode tests can feed it times.
    /// </summary>
    public sealed class HitchLogGate
    {
        private readonly float _intervalSeconds;
        private float _lastLine;
        private int _hitches;
        private float _worstMs = -1f;
        private float _worstAt;
        private string _worstDetail;

        public HitchLogGate(float intervalSeconds)
        {
            _intervalSeconds = intervalSeconds;
            _lastLine = -intervalSeconds;
        }

        /// <summary>Counts a hitch at <paramref name="now"/> and keeps it when it's the slowest since the last line.</summary>
        public void Add(float now, float frameMs, string detail)
        {
            _hitches++;
            if (frameMs > _worstMs)
            {
                _worstMs = frameMs;
                _worstAt = now;
                _worstDetail = detail;
            }
        }

        /// <summary>
        /// True when a line is due: a hitch is waiting and the interval since the last line is up. Call it every frame
        /// (or every second) as well as after <see cref="Add"/>, so a held-back hitch is written once the interval ends.
        /// </summary>
        public bool TryTake(float now, out Line line)
        {
            if (_hitches == 0 || now - _lastLine < _intervalSeconds)
            {
                line = default;
                return false;
            }

            line = new Line
            {
                FrameMs = _worstMs,
                SecondsAgo = now - _worstAt,
                Hitches = _hitches,
                Detail = _worstDetail,
            };
            _lastLine = now;
            _hitches = 0;
            _worstMs = -1f;
            _worstDetail = null;
            return true;
        }

        public struct Line
        {
            /// <summary>The slowest hitch since the last line.</summary>
            public float FrameMs;

            /// <summary>How long before the line that hitch was, so its time can be read back from the line's.</summary>
            public float SecondsAgo;

            /// <summary>Hitches since the last line, the slowest included.</summary>
            public int Hitches;

            public string Detail;
        }
    }
}
