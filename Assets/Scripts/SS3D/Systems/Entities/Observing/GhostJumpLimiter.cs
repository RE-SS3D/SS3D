using System.Collections.Generic;

namespace SS3D.Systems.Entities.Observing
{
    /// <summary>
    /// Server: at most <see cref="MaxPerWindow"/> ghost-jump requests (list and jump together) per client in any
    /// <see cref="WindowSeconds"/>; the rest are dropped. A client's history goes when it disconnects. Times are seconds
    /// on any monotonic clock.
    /// </summary>
    public sealed class GhostJumpLimiter
    {
        public const int MaxPerWindow = 4;
        public const double WindowSeconds = 1.0;

        private readonly Dictionary<int, Queue<double>> _requests = new();

        /// <summary>Counts a request from <paramref name="clientId"/>; false when it is over the limit and dropped.</summary>
        public bool TryTake(int clientId, double now)
        {
            if (!_requests.TryGetValue(clientId, out Queue<double> times))
                _requests[clientId] = times = new Queue<double>(MaxPerWindow);

            while (times.Count > 0 && now - times.Peek() >= WindowSeconds)
                times.Dequeue();

            if (times.Count >= MaxPerWindow)
                return false;

            times.Enqueue(now);
            return true;
        }

        public void Forget(int clientId) => _requests.Remove(clientId);

        public void Clear() => _requests.Clear();

        /// <summary>Clients with a request history; for tests.</summary>
        public int TrackedClients => _requests.Count;
    }
}
