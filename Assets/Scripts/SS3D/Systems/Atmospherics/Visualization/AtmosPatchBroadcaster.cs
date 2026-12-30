using System;
using System.Collections.Generic;

namespace SS3D.Systems.Atmospherics.Visualization
{
    /// <summary>
    /// Server: picks which chunk patches go to remote clients each atmos tick, so pure clients (which have no local
    /// <see cref="AtmosSimulation"/>) can build a matching atlas. See
    /// Documents/architecture/2026-07_atmos-client-visualization-sync.md.
    /// <para>
    /// A chunk goes out whole the first time, and again after a client starts observing, so the newcomer has every cell
    /// of what changes; after that only its changed cells (a delta). Every client gets every broadcast patch, so each one
    /// holds the cells a delta leaves out. Up to <see cref="MaxPatchBytesPerTick"/> a tick, oldest chunk first.
    /// </para>
    /// </summary>
    public sealed class AtmosPatchBroadcaster : IDisposable
    {
        /// <summary>
        /// Keeps a client under 300 KB/s of patches with room for transport overhead, however much of the station changes
        /// at once: what 16 raw whole chunks cost. Chunks over it wait their turn, oldest first.
        /// </summary>
        public const int MaxPatchBytesPerTick = 16 * AtmosChunkPatch.WireBytes;

        private readonly AtmosDirtyChunkTracker _tracker = new();
        private readonly ulong[] _changedCells = new ulong[AtmosChunkPatch.ChangedWords];

        // Chunks broadcast whole since the last client began observing: after that, only their changed cells go out.
        private readonly HashSet<int> _chunksSentWhole = new();
        private readonly HashSet<int> _remoteClientIds = new();
        private uint _lastTick;

        /// <summary>Builds the patches; Room air's resync borrows it for its one-client copies.</summary>
        public AtmosChunkPatchBuilder Builder { get; } = new();

        /// <summary>Chunk patches the last broadcast sent.</summary>
        public int LastPatchChunks { get; private set; }

        /// <summary>Bytes of chunk patches the last broadcast sent to each client (<see cref="AtmosChunkPatchSerializer.MeasureBytes"/>).</summary>
        public int LastPatchBytes { get; private set; }

        /// <summary>
        /// Sends each visually-dirty chunk through <paramref name="send"/>, recorded in <see cref="AtmosSentWind"/> at
        /// <paramref name="tick"/>. <paramref name="remoteClientIds"/> are the remote clients observing now: none and
        /// nothing is built (the host's atlas is local); one not there last call has every chunk go out whole again.
        /// </summary>
        public void Broadcast(AtmosSimulation simulation, IReadOnlyCollection<int> remoteClientIds, uint tick, Action<AtmosChunkPatch> send)
        {
            LastPatchChunks = 0;
            LastPatchBytes = 0;
            if (simulation == null || !TrackRemoteClients(remoteClientIds))
                return;

            // A lower tick is a new session: AtmosSentWind starts afresh, and so does what each client was sent whole.
            if (tick < _lastTick)
                _chunksSentWhole.Clear();
            _lastTick = tick;

            _tracker.Update(simulation);
            while (LastPatchBytes < MaxPatchBytesPerTick && _tracker.TryTakeDirtyChunk(out int chunkIndex))
            {
                _tracker.TakeChangedCells(chunkIndex, _changedCells);
                int changed = AtmosChunkPatch.Count(_changedCells);
                bool whole = _chunksSentWhole.Add(chunkIndex) || changed == AtmosChunkPatch.CellCount;
                if (!whole && changed == 0)
                    continue;

                AtmosChunkPatch patch = Builder.Build(simulation, chunkIndex);
                patch.Changed = whole ? null : _changedCells;
                _tracker.MarkCellsChanged(chunkIndex, Builder.FadingCells);
                LastPatchBytes += AtmosChunkPatchSerializer.MeasureBytes(patch);
                send(AtmosSentWind.Sent(patch, tick));
                LastPatchChunks++;
            }
        }

        /// <summary>The chunk goes out whole again: its map is gone, and another may take its place.</summary>
        public void Forget(int chunkIndex) => _chunksSentWhole.Remove(chunkIndex);

        /// <summary>Forgets every chunk and client, as for a new simulation.</summary>
        public void Reset()
        {
            _tracker.Dispose();
            _chunksSentWhole.Clear();
            _remoteClientIds.Clear();
            _lastTick = 0;
            LastPatchChunks = 0;
            LastPatchBytes = 0;
        }

        public void Dispose() => Reset();

        // True while any remote client observes. A newcomer since the last call has every chunk go out whole again: the
        // broadcast reaches observers, so one that connected but hadn't loaded in yet missed the whole chunks before.
        private bool TrackRemoteClients(IReadOnlyCollection<int> clientIds)
        {
            bool joined = false;
            foreach (int clientId in clientIds)
                joined |= !_remoteClientIds.Contains(clientId);

            if (joined)
                _chunksSentWhole.Clear();

            _remoteClientIds.Clear();
            _remoteClientIds.UnionWith(clientIds);
            return _remoteClientIds.Count > 0;
        }
    }
}
