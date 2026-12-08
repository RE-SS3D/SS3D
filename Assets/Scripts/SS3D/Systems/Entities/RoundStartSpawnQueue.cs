using System;
using System.Collections.Generic;
using System.Diagnostics;
using SS3D.Logging;

namespace SS3D.Systems.Entities
{
    /// <summary>
    /// Server: spreads the round-start spawns over frames, so a full lobby does not freeze every client at once.
    /// The first player spawns in the round-start frame, then players spawn until <see cref="BudgetMs"/> of the
    /// frame is spent, at least one a frame. The finished callback runs once the queue is empty. Generic over the
    /// player so EditMode tests can drive it without networked players.
    /// </summary>
    internal sealed class RoundStartSpawnQueue<TPlayer>
    {
        /// <summary>Spawn time one frame may spend; a warm human with its loadout takes about 13 ms, the first ~90.</summary>
        public const double BudgetMs = 8d;

        private readonly Queue<TPlayer> _pending = new();
        private readonly Func<TPlayer, bool> _canSpawn;
        private readonly Action<TPlayer> _spawn;
        private readonly Action _finished;
        private readonly object _logContext;

        private bool _running;
        private int _spawned;
        private int _frames;
        private double _workMs;

        /// <param name="canSpawn">Checked as each player's turn comes: false skips them (left, observing or in round).</param>
        /// <param name="spawn">Spawns one player.</param>
        /// <param name="finished">Runs once, after the last queued player.</param>
        /// <param name="logContext">Names the summary line's sender.</param>
        public RoundStartSpawnQueue(Func<TPlayer, bool> canSpawn, Action<TPlayer> spawn, Action finished, object logContext)
        {
            _logContext = logContext;
            _canSpawn = canSpawn;
            _spawn = spawn;
            _finished = finished;
        }

        /// <summary>Whether round-start players are still waiting to spawn.</summary>
        public bool Running => _running;

        /// <summary>Queues <paramref name="players"/> in order and spawns the first of them now.</summary>
        public void Begin(IEnumerable<TPlayer> players)
        {
            Cancel();
            foreach (TPlayer player in players)
            {
                _pending.Enqueue(player);
            }

            _running = true;
            RunFrame();
        }

        /// <summary>Spawns this frame's share. Call once a frame.</summary>
        public void RunFrame()
        {
            if (!_running)
            {
                return;
            }

            long start = Stopwatch.GetTimestamp();
            long deadline = start + (long)(BudgetMs * Stopwatch.Frequency / 1000d);
            bool ran = false;
            while (_pending.Count > 0 && (!ran || Stopwatch.GetTimestamp() < deadline))
            {
                TPlayer player = _pending.Dequeue();
                if (!_canSpawn(player))
                {
                    continue;
                }

                ran = true;
                _spawned++;
                _spawn(player);
            }

            _frames++;
            _workMs += (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency;
            if (_pending.Count > 0)
            {
                return;
            }

            Log.Information(_logContext, "Spawned {count} round-start players over {frames} frames ({ms} ms of work)",
                Logs.ServerOnly, _spawned, _frames, Math.Round(_workMs));
            Cancel();
            _finished();
        }

        /// <summary>Drops every waiting player without spawning them or running the finished callback.</summary>
        public void Cancel()
        {
            _pending.Clear();
            _running = false;
            _spawned = 0;
            _frames = 0;
            _workMs = 0d;
        }
    }
}
