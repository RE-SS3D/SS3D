namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Server: what it does to an owner's ragdoll pose before it keeps and relays it (Documents/architecture/
    /// 2026-12_body-network-state.md). Drops one <see cref="PoseRelayGuard"/> refuses, and puts the rest on the server's ticks,
    /// which the body's events and every watcher's clock run on: the owner's ticks run a few behind, so its pose would always
    /// be late for the clock (<see cref="OwnerTickOffset"/>, measured afresh for each collapse).
    /// </summary>
    public sealed class OwnerPoseRelay
    {
        private readonly PoseRelayGuard _guard = new();
        private readonly OwnerTickOffset _offset = new();
        private byte _collapse;

        /// <summary>False to drop <paramref name="snapshot"/>; otherwise its tick is now on the server's ticks.</summary>
        public bool TryRestamp(ref RagdollPoseSnapshot snapshot, uint serverTick)
        {
            if (!_guard.Accept(serverTick, snapshot.Tick))
            {
                return false;
            }

            if (snapshot.Collapse != _collapse)
            {
                _offset.Reset();
                _collapse = snapshot.Collapse;
            }

            snapshot.Tick = _offset.ToServerTick(snapshot.Tick, serverTick);
            return true;
        }

        /// <summary>A new owner: a fresh allowance, and its ticks may run on another offset, even for a reused collapse number.</summary>
        public void Reset()
        {
            _guard.Reset();
            _offset.Reset();
            _collapse = 0;
        }
    }
}
