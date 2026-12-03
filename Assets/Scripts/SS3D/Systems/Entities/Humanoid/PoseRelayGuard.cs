namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Server: what it relays of one owner's ragdoll pose, until Phase 5 puts every ragdoll on the server
    /// (Documents/architecture/2026-12_body-network-state.md). An honest owner sends at most two a tick (a held-back pose and
    /// the current one), and its ticks run near the server's; a modified client could flood the relay, or send a far-future
    /// tick that would hold watchers' render clock on its fall. Pure C#, so EditMode tests drive it (<c>PoseRelayGuardTests</c>).
    /// </summary>
    public sealed class PoseRelayGuard
    {
        /// <summary>Poses relayed per server tick on average: a held-back one and the current one.</summary>
        public const int PerTick = 2;

        /// <summary>How many may arrive at once: a few ticks' worth bunched up by the network.</summary>
        public const int Burst = 8;

        /// <summary>How far a pose's tick may run ahead of the server's: one second at 30 ticks a second.</summary>
        public const uint MaxLeadTicks = 30;

        private bool _started;
        private uint _lastTick;
        private int _tokens;

        /// <summary>Whether to relay a pose stamped <paramref name="poseTick"/> arriving at server tick <paramref name="serverTick"/>.</summary>
        public bool Accept(uint serverTick, uint poseTick)
        {
            if (poseTick > serverTick && poseTick - serverTick > MaxLeadTicks)
            {
                return false;
            }

            if (!_started)
            {
                _started = true;
                _tokens = Burst;
            }
            else if (serverTick > _lastTick)
            {
                long refill = (long)(serverTick - _lastTick) * PerTick;
                _tokens = (int)System.Math.Min(Burst, _tokens + refill);
            }

            _lastTick = serverTick;
            if (_tokens == 0)
            {
                return false;
            }

            _tokens--;
            return true;
        }

        /// <summary>A new owner starts with a full allowance.</summary>
        public void Reset() => _started = false;
    }
}
