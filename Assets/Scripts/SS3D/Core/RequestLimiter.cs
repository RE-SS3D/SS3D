using System.Collections.Generic;

namespace SS3D.Core
{
    /// <summary>
    /// Server: at most <see cref="MaxPerWindow"/> requests per client in any <see cref="WindowSeconds"/>; the rest are
    /// refused. A feature keeps one per set of RPCs it limits together (ghost jump's list and jump, the admin inspector's
    /// requests) and forgets a client when it disconnects. Times are seconds on any monotonic clock.
    /// </summary>
    public sealed class RequestLimiter
    {
        private readonly Dictionary<int, Queue<double>> _requests = new();

        public RequestLimiter(int maxPerWindow, double windowSeconds = 1.0)
        {
            MaxPerWindow = maxPerWindow;
            WindowSeconds = windowSeconds;
        }

        public int MaxPerWindow { get; }

        public double WindowSeconds { get; }

        /// <summary>Clients with a request history; for tests.</summary>
        public int TrackedClients => _requests.Count;

        /// <summary>Counts a request from <paramref name="clientId"/>; false when it is over the limit and refused.</summary>
        public bool TryTake(int clientId, double now)
        {
            if (!_requests.TryGetValue(clientId, out Queue<double> times))
            {
                _requests[clientId] = times = new Queue<double>(MaxPerWindow);
            }

            while (times.Count > 0 && now - times.Peek() >= WindowSeconds)
            {
                times.Dequeue();
            }

            if (times.Count >= MaxPerWindow)
            {
                return false;
            }

            times.Enqueue(now);
            return true;
        }

        public void Forget(int clientId) => _requests.Remove(clientId);

        public void Clear() => _requests.Clear();
    }
}
