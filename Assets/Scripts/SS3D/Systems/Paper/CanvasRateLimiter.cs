using System.Collections.Generic;

namespace SS3D.Systems.Paper
{
    /// <summary>
    /// Server: how often each connection may confirm canvas edits, whichever page they write on. A token bucket:
    /// <see cref="CanvasLimits.CommitBurst"/> Confirms back to back, then one every
    /// <see cref="CanvasLimits.CommitRefillSeconds"/>. Time is passed in so tests can drive it.
    /// </summary>
    public sealed class CanvasRateLimiter
    {
        private readonly Dictionary<int, (float Tokens, float Stamp)> _buckets = new();
        private readonly int _burst;
        private readonly float _refillSeconds;

        public CanvasRateLimiter(int burst = CanvasLimits.CommitBurst, float refillSeconds = CanvasLimits.CommitRefillSeconds)
        {
            _burst = burst;
            _refillSeconds = refillSeconds;
        }

        /// <summary>The one the server uses.</summary>
        public static CanvasRateLimiter Shared { get; } = new();

        /// <summary>Takes a Confirm from <paramref name="clientId"/>'s allowance; false while it's spent.</summary>
        public bool TryConsume(int clientId, float now)
        {
            if (!_buckets.TryGetValue(clientId, out (float Tokens, float Stamp) bucket))
            {
                bucket = (_burst, now);
            }

            float refilled = bucket.Tokens + ((now - bucket.Stamp) / _refillSeconds);
            if (refilled > _burst)
            {
                refilled = _burst;
            }

            if (refilled < 1f)
            {
                _buckets[clientId] = (refilled, now);
                return false;
            }

            _buckets[clientId] = (refilled - 1f, now);
            return true;
        }

        /// <summary>Forgets a connection (it left).</summary>
        public void Forget(int clientId) => _buckets.Remove(clientId);
    }
}
