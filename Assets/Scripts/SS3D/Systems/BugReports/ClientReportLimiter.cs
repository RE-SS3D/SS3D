using System.Collections.Generic;

namespace SS3D.Systems.BugReports
{
    /// <summary>
    /// Server: at most <see cref="MaxPerHour"/> automatic client reports per player in any hour, keyed by ckey so
    /// reconnecting doesn't reset it. Time is passed in so tests can drive it.
    /// </summary>
    public sealed class ClientReportLimiter
    {
        public const int MaxPerHour = 10;
        private const float WindowSeconds = 3600f;

        private readonly Dictionary<string, Queue<float>> _accepted = new();

        public bool TryTake(string ckey, float now)
        {
            if (!_accepted.TryGetValue(ckey, out Queue<float> times))
            {
                times = new Queue<float>();
                _accepted[ckey] = times;
            }

            while (times.Count > 0 && now - times.Peek() >= WindowSeconds)
            {
                times.Dequeue();
            }

            if (times.Count >= MaxPerHour)
            {
                return false;
            }

            times.Enqueue(now);
            return true;
        }
    }
}
