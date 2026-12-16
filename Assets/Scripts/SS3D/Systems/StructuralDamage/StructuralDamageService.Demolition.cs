using System.Collections.Generic;
using System.Diagnostics;
using SS3D.Systems.Tile;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// Blast demolition spread over frames. A Syndicate bomb destroys hundreds of walls and floors, and taking each off
    /// the map (tile clear, adjacency, underfloor, wreckage, despawns) froze a dedicated server for over a second, every
    /// client with it. With <see cref="DefersBlastDemolition"/> on, a blast still decides everything in its own frame:
    /// integrity, crew damage, pushes and flames, and a destroyed piece is marked Destroyed at once. Only its removal
    /// waits here, strongest force first, so the station comes apart from the epicenter outward a few milliseconds a
    /// frame. A Destroyed piece still standing counts as open to the next blast (<see cref="BlastResolutionService"/>),
    /// and further hits pass over it.
    /// </summary>
    public sealed partial class StructuralDamageService
    {
        private enum DemolitionKind : byte
        {
            /// <summary>Off its layer, with its wreckage or break sound.</summary>
            Structure,

            /// <summary>A glazed window's glass: the empty frame takes its place.</summary>
            Glass,

            /// <summary>A floor or plenum blown out; a plenum takes what stood on it.</summary>
            Floor,
        }

        private sealed class PendingDemolition
        {
            public PlacedTileObject Placed;
            public TileCoord Coord;
            public float Force;
            public DemolitionKind Kind;
            public StructuralDamageSource Source;
            public int Order;

            /// <summary>Taken off early, round a body the blast is about to throw (<see cref="DemolishAround"/>).</summary>
            public bool Done;
        }

        private readonly List<PendingDemolition> _pending = new();
        private readonly Dictionary<PlacedTileObject, PendingDemolition> _pendingByPlaced = new();
        private int _nextPending;
        private int _sortedUpTo;
        private int _enqueued;
        private int _remaining;

        /// <summary>Frames and time the current queue has taken, for the summary line once it empties.</summary>
        private int _drainFrames;
        private double _drainMs;

        /// <summary>
        /// Queue blast removals instead of making them at once. Off by default, so EditMode tests and callers without a
        /// frame loop see a blast's result straight away; <see cref="StructuralDamageSubSystem"/> turns it on and drains.
        /// </summary>
        public bool DefersBlastDemolition { get; set; }

        public int PendingDemolitions => _remaining;

        /// <summary>
        /// Runs queued removals, strongest first, until <paramref name="deadlineTicks"/> (<see cref="Stopwatch"/> ticks)
        /// passes; <paramref name="atLeastOne"/> guarantees progress on a frame already over budget.
        /// </summary>
        /// <returns>The removals still waiting.</returns>
        public int RunPendingDemolition(long deadlineTicks, bool atLeastOne)
        {
            if (PendingDemolitions == 0)
                return 0;

            long start = Stopwatch.GetTimestamp();
            SortNewDemolitions();
            bool ran = false;
            while (_nextPending < _pending.Count && (!ran && atLeastOne || Stopwatch.GetTimestamp() < deadlineTicks))
            {
                PendingDemolition next = _pending[_nextPending];
                _pending[_nextPending] = null;
                _nextPending++;
                if (next.Done)
                    continue;
                Demolish(next);
                ran = true;
            }

            _drainFrames++;
            _drainMs += (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency;
            if (_remaining == 0)
                EndDrain();
            return _remaining;
        }

        /// <summary>Logs the drained queue's summary and empties it for the next blast.</summary>
        private void EndDrain()
        {
            SS3D.Logging.Log.Information(nameof(StructuralDamageService),
                "Blast demolition removed {count} pieces over {frames} frames ({ms:F0} ms of work)",
                SS3D.Logging.Logs.Generic, _enqueued, _drainFrames, _drainMs);
            _pending.Clear();
            _pendingByPlaced.Clear();
            TileRemovalSchedule.Clear();
            _nextPending = 0;
            _sortedUpTo = 0;
            _enqueued = 0;
            _remaining = 0;
            _salvage.ResetBlastBudget();
            _drainFrames = 0;
            _drainMs = 0d;
        }

        /// <summary>Runs every queued removal now.</summary>
        public void FlushDemolition() => RunPendingDemolition(long.MaxValue, atLeastOne: true);

        /// <summary>
        /// Runs the queued removals within <paramref name="radius"/> tiles of <paramref name="center"/> now, so a body
        /// the blast throws flies through the breach instead of stopping against a wall that is only waiting to go.
        /// </summary>
        public void DemolishAround(TileCoord center, int radius)
        {
            if (_remaining == 0)
                return;

            // Sorted first, so the drain never re-sorts an entry this marks done.
            SortNewDemolitions();
            for (int i = _nextPending; i < _pending.Count; i++)
            {
                PendingDemolition pending = _pending[i];
                if (pending.Done || pending.Coord.MapId != center.MapId
                    || System.Math.Abs(pending.Coord.Grid.x - center.Grid.x) > radius
                    || System.Math.Abs(pending.Coord.Grid.y - center.Grid.y) > radius)
                {
                    continue;
                }

                pending.Done = true;
                Demolish(pending);
            }

            if (_remaining == 0)
                EndDrain();
        }

        /// <summary>
        /// Queues <paramref name="placed"/>'s removal when deferring. A piece already queued keeps its place; a window
        /// whose glass is queued and whose frame then breaks too goes as a whole instead.
        /// </summary>
        private bool TryDeferDemolition(PlacedTileObject placed, TileCoord coord, float force, DemolitionKind kind,
            StructuralDamageSource source = StructuralDamageSource.Blast)
        {
            if (!DefersBlastDemolition)
                return false;

            if (_pendingByPlaced.TryGetValue(placed, out PendingDemolition queued))
            {
                if (queued.Kind == DemolitionKind.Glass && kind == DemolitionKind.Structure)
                    queued.Kind = DemolitionKind.Structure;
                return true;
            }

            var pending = new PendingDemolition
            {
                Placed = placed, Coord = coord, Force = force, Kind = kind, Source = source, Order = _enqueued++,
            };
            _pending.Add(pending);
            _pendingByPlaced[placed] = pending;
            TileRemovalSchedule.Add(placed);
            _remaining++;
            return true;
        }

        /// <summary>
        /// Whether a hit on <paramref name="target"/> passes over it because it is already queued to go. Only the frame
        /// of a window whose glass is queued still takes hits: the empty frame inherits its integrity.
        /// </summary>
        private bool PassesOverQueued(StructuralHitTarget target) =>
            _pendingByPlaced.TryGetValue(target.Placed, out PendingDemolition queued)
            && !(queued.Kind == DemolitionKind.Glass && target.Piece == StructuralPiece.Frame);

        private bool TurfAwaitsDemolition(TileCoord coord) =>
            _pendingByPlaced.Count > 0
            && _query.TryGetOccupant(coord, TileLayer.Turf, Direction.North, out ITileOccupant turf)
            && turf is PlacedTileObject placed && _pendingByPlaced.ContainsKey(placed);

        private bool PlenumAwaitsDemolition(TileCoord coord) =>
            _pendingByPlaced.Count > 0
            && _query.TryGetOccupant(coord, TileLayer.Plenum, Direction.North, out ITileOccupant plenum)
            && plenum is PlacedTileObject placed && _pendingByPlaced.ContainsKey(placed);

        /// <summary>Strongest first within what was queued since the last drain; queue order breaks ties.</summary>
        private void SortNewDemolitions()
        {
            int from = System.Math.Max(_sortedUpTo, _nextPending);
            if (_pending.Count - from > 1)
            {
                _pending.Sort(from, _pending.Count - from, Comparer<PendingDemolition>.Create((a, b) =>
                {
                    int byForce = b.Force.CompareTo(a.Force);
                    return byForce != 0 ? byForce : a.Order.CompareTo(b.Order);
                }));
            }

            _sortedUpTo = _pending.Count;
        }

        private void Demolish(PendingDemolition pending)
        {
            PlacedTileObject placed = pending.Placed;
            _pendingByPlaced.Remove(placed);
            TileRemovalSchedule.Remove(placed);
            _remaining--;

            // Gone already: a plenum's removal took it, the round reset, or someone took it apart meanwhile.
            if (placed == null || placed.tileObjectSO == null || _query == null
                || !_query.TryGetOccupant(pending.Coord, placed.Layer, placed.Direction, out ITileOccupant occupant)
                || !ReferenceEquals(occupant, placed))
            {
                return;
            }

            switch (pending.Kind)
            {
                case DemolitionKind.Glass:
                    if (!BreakGlassNow(placed, pending.Coord, pending.Source, pending.Force))
                        RemoveDestroyed(placed, pending.Coord, pending.Source, pending.Force);
                    break;
                case DemolitionKind.Floor:
                    RemoveDestroyedFloor(placed, pending.Coord, pending.Force);
                    break;
                default:
                    RemoveDestroyed(placed, pending.Coord, pending.Source, pending.Force);
                    break;
            }
        }
    }
}
