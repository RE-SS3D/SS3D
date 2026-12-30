using System;
using System.Collections.Generic;
using System.Linq;
using FishNet.Connection;
using FishNet.Managing.Server;
using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Networking
{
    /// <summary>A body a client can look out from, with the <see cref="Networking.ObserverPacer"/> for it.</summary>
    public interface IObserverPaced
    {
        ObserverPacer ObserverPacer { get; }
    }

    /// <summary>
    /// Server: what a player's client starts and stops observing as their body crosses into another <see cref="HysteresisGridCondition"/>
    /// cell, a few objects a tick and the nearest first. All at once it was ~900 objects on Firststation, in one network tick:
    /// the client froze for 300 to 600 ms as they spawned, mid-walk. What appears at a crossing is a cell away, out of sight.
    /// What a crossing leaves behind goes the same way. Left to FishNet's round, which takes 10 s on a station of 54,000 objects,
    /// a client walked away from less than it met and kept most of the station, each frame slower than the last.
    /// </summary>
    public sealed class ObserverPacer
    {
        /// <summary>Objects shown a tick: a client spends about 0.7 ms on each, so ~8 ms of one of its frames.</summary>
        public const int ObjectsPerTick = 12;

        /// <summary>A longer queue goes faster, to be through within this many ticks (2 s): a teleport is owed a whole new window.</summary>
        public const int MostTicks = 60;

        /// <summary>
        /// Most objects a tick for a body that just appeared (<see cref="Focus"/>), however long the queue: ~7,000 on Firststation.
        /// Within <see cref="MostTicks"/> that was over 100 a tick, more than a client builds in one: it fell behind, and froze
        /// for a second building the rest at once. This many take it about 10 ms.
        /// </summary>
        public const int LandingPerTick = 30;

        /// <summary>
        /// Objects FishNet's round may drop a tick once the crossing's own are gone (<see cref="_leaving"/>): what moved out of
        /// reach by itself. The rest are asked about again on its next round.
        /// </summary>
        public const int DropsPerTick = 12;

        /// <summary>Nearer than this is sent at once: after a teleport the body must not stand in an empty room (metres).</summary>
        public const float AtOnceMetres = 12f;

        /// <summary>
        /// Ticks a crossing into the next cell takes to go through the station's objects: 0.1 s. In one tick it held up
        /// everybody's, for some 20 ms on a small server with a station of 13,000.
        /// </summary>
        public const int LookTicks = 4;

        private readonly List<(float SqrDistance, NetworkObject Object)> _waiting = new();
        private readonly List<(float SqrDistance, NetworkObject Object)> _leaving = new();

        /// <summary>What was spawned at the crossing, as far as it has still to be looked at. Empty between crossings.</summary>
        private readonly List<NetworkObject> _look = new();
        private readonly List<NetworkObject> _slice = new();
        private readonly NearGrids _grids = new();
        private Vector2Int? _cell;
        private int _next;
        private int _nextLeaving;
        private int _looked;
        private bool _sending;
        private bool _landing;
        private int _drops;

        /// <summary>
        /// While a crossing is being sent, whether an object <paramref name="sqrDistance"/> from the body must wait for it:
        /// FishNet's own round over the grid objects reaches them in clumps. Something new close by never waits.
        /// </summary>
        public bool Holds(float sqrDistance) => !_sending && (IsLooking || _next < _waiting.Count) && sqrDistance >= AtOnceMetres * AtOnceMetres;

        /// <summary>Whether the client has, or is being sent, what is built on <paramref name="grid"/>.</summary>
        public bool IsNear(ShuttleGrid grid) => _grids.Contains(grid);

        /// <summary>Whether a body that just appeared is still being sent its surroundings, at <see cref="LandingPerTick"/>.</summary>
        internal bool IsLanding => _landing;

        /// <summary>What is still to come, in the order it is sent once <see cref="SortQueues"/> has run.</summary>
        internal IEnumerable<NetworkObject> Waiting => _waiting.Skip(_next).Select(entry => entry.Object);

        internal bool IsLooking => _look.Count > 0;

        /// <summary>Whether an object now out of reach may go this tick.</summary>
        public bool TakeDrop() => _sending || (!IsLooking && _nextLeaving >= _leaving.Count && _drops++ < DropsPerTick);

        /// <summary>
        /// The client looks out from this body from now on: it joined, respawned, died or came back. What stands close by is
        /// sent at once and the rest of the station near it over the next seconds (<see cref="LandingPerTick"/>): all together it was 4,000 to 6,000 objects on
        /// Firststation, 50 to 90 ms of one server tick for everybody. What doesn't depend on where the body is (ghosts) is
        /// settled at once, so no ghost stays on the screen of someone who came back to life.
        /// </summary>
        public void Focus(ServerObjects objects, NetworkConnection viewer, Vector3 position)
        {
            _slice.Clear();
            foreach (NetworkObject candidate in objects.Spawned.Values)
            {
                if (candidate != null && (candidate.NetworkObserver == null || !candidate.NetworkObserver.OnlyNearBody))
                    _slice.Add(candidate);
            }

            _slice.Sort(RootsFirst);
            objects.RebuildObservers(_slice, viewer);

            _cell = null;
            StartLanding();
            Tick(objects, viewer, position);
        }

        internal void StartLanding() => _landing = true;

        /// <summary>Once a network tick, for the body a client looks out from.</summary>
        public void Tick(ServerObjects objects, NetworkConnection viewer, Vector3 position)
        {
            Vector2Int cell = TileObserverConstants.GetHashGridCell(position);
            bool gridCame = _grids.Update(SceneRegistry<ShuttleGrid>.All, position);
            if (_cell != cell || gridCame)
            {
                bool walked = IsNextTo(_cell, cell);
                _cell = cell;
                StartLook(objects.Spawned.Values);
                if (!walked)
                    Look(viewer, position, cell, _look.Count);
            }

            if (IsLooking)
                LookOneTick(viewer, position, cell);
            if (IsLooking)
                return;

            TakeSlices();
            if (_slice.Count == 0)
                return;

            _sending = true;
            try
            {
                objects.RebuildObservers(_slice, viewer);
            }
            finally
            {
                _sending = false;
            }
        }

        /// <summary>
        /// Whether a body came to <paramref name="to"/> on foot, where it still stands in what its client has. One that was put
        /// somewhere else is owed what is close by this very tick.
        /// </summary>
        public static bool IsNextTo(Vector2Int? from, Vector2Int to) =>
            from is { } cell && Mathf.Abs(cell.x - to.x) <= 1 && Mathf.Abs(cell.y - to.y) <= 1;

        /// <summary>Where the tick's share of <paramref name="sorted"/> (nearest first) that starts at <paramref name="from"/> ends, <paramref name="most"/> objects at most beside what is close by.</summary>
        public static int SliceEnd<T>(IReadOnlyList<(float SqrDistance, T Object)> sorted, int from, int most = int.MaxValue)
        {
            int share = Math.Min(most, Math.Max(ObjectsPerTick, (sorted.Count + MostTicks - 1) / MostTicks));
            int end = Math.Min(from + share, sorted.Count);
            while (end < sorted.Count && sorted[end].SqrDistance < AtOnceMetres * AtOnceMetres)
                end++;
            return end;
        }

        /// <summary>Moves this tick's share of <paramref name="queue"/> into the slice, and empties the queue at its end.</summary>
        private void TakeSlice(List<(float SqrDistance, NetworkObject Object)> queue, ref int next, int most = int.MaxValue)
        {
            if (next >= queue.Count)
                return;

            int end = SliceEnd(queue, next, most);
            for (; next < end; next++)
            {
                if (queue[next].Object != null && queue[next].Object.IsSpawned)
                    _slice.Add(queue[next].Object);
            }

            if (next < queue.Count)
                return;

            queue.Clear();
            next = 0;
        }

        // The order FishNet spawns in: an object before those in it, then by initialize order.
        private static int RootsFirst(NetworkObject a, NetworkObject b) =>
            a.IsNested != b.IsNested ? a.IsNested.CompareTo(b.IsNested) : a.GetInitializeOrder().CompareTo(b.GetInitializeOrder());

        /// <summary>
        /// Begins going through all that is spawned, for new queues in place of the last crossing's. Nothing is sent from them
        /// until it is through, as only then are they in order.
        /// </summary>
        internal void StartLook(IEnumerable<NetworkObject> spawned)
        {
            _waiting.Clear();
            _next = 0;
            _leaving.Clear();
            _nextLeaving = 0;
            _looked = 0;
            _look.Clear();
            _look.AddRange(spawned);
        }

        /// <summary>One of the <see cref="LookTicks"/> shares of a look.</summary>
        internal void LookOneTick(NetworkConnection viewer, Vector3 position, Vector2Int cell) =>
            Look(viewer, position, cell, (_look.Count + LookTicks - 1) / LookTicks);

        /// <summary>Looks at the next <paramref name="count"/> objects. Past the last, the queues are put in order.</summary>
        private void Look(NetworkConnection viewer, Vector3 position, Vector2Int cell, int count)
        {
            int end = Math.Min(_looked + count, _look.Count);
            for (; _looked < end; _looked++)
            {
                // What sits in or on another object comes with it, but a moving grid's parts are sent like the station's.
                NetworkObject candidate = _look[_looked];
                if (candidate == null || !candidate.IsSpawned || candidate.IsNested)
                    continue;

                // One that shows for another reason than being near (a ghost) is not dropped for being far.
                bool observed = candidate.Observers.Contains(viewer);
                if (observed && (candidate.NetworkObserver == null || !candidate.NetworkObserver.OnlyNearBody))
                    continue;

                NetworkBehaviour parent = candidate.RuntimeParentNetworkBehaviour;
                ShuttleGrid grid = parent as ShuttleGrid;
                if (parent != null && grid == null)
                    continue;

                Vector3 at = candidate.transform.position;
                bool inReach = grid != null
                    ? _grids.Contains(grid)
                    : HysteresisGridCondition.IsObserved(cell, TileObserverConstants.GetHashGridCell(at), observed);
                Queue(candidate, (at - position).sqrMagnitude, observed, inReach, isHull: grid != null);
            }

            if (_looked < _look.Count)
                return;

            _look.Clear();
            SortQueues();
        }

        internal void SortQueues()
        {
            _waiting.Sort((a, b) => a.SqrDistance.CompareTo(b.SqrDistance));
            _leaving.Sort((a, b) => b.SqrDistance.CompareTo(a.SqrDistance)); // The furthest goes first.
        }

        /// <summary>
        /// Where a part of a near grid stands in the queue: right behind what is close by, before the rest of the station. The
        /// grid may still be in hyperspace, far off, and about to appear at a dock near the body (<see cref="NearGrids"/>): sent
        /// by that distance it came last, and its hull was put together in plain view.
        /// </summary>
        public static float HullSqrDistance(float sqrDistance) => Mathf.Min(sqrDistance, AtOnceMetres * AtOnceMetres);

        /// <summary>
        /// An object the client has but no longer reaches is queued to go, and the other way round to come: a moving grid's part
        /// (<paramref name="isHull"/>) by its <see cref="HullSqrDistance"/>.
        /// </summary>
        internal void Queue(NetworkObject candidate, float sqrDistance, bool observed, bool inReach, bool isHull = false)
        {
            if (inReach == observed)
                return;

            if (observed)
                _leaving.Add((sqrDistance, candidate));
            else
                _waiting.Add((isHull ? HullSqrDistance(sqrDistance) : sqrDistance, candidate));
        }

        /// <summary>Takes the tick's share of both queues, and starts its count of <see cref="TakeDrop"/> again.</summary>
        internal void TakeSlices()
        {
            _drops = 0;
            _slice.Clear();
            // A crossing meanwhile collects what is still to come again, so the cap stays until all of it is there.
            TakeSlice(_waiting, ref _next, _landing ? LandingPerTick : int.MaxValue);
            _landing &= _waiting.Count > 0;
            TakeSlice(_leaving, ref _nextLeaving);
        }
    }
}
