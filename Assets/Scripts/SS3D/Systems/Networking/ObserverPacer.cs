using System;
using System.Collections.Generic;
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

        private readonly List<(float SqrDistance, NetworkObject Object)> _waiting = new();
        private readonly List<(float SqrDistance, NetworkObject Object)> _leaving = new();
        private readonly List<NetworkObject> _slice = new();
        private readonly NearGrids _grids = new();
        private Vector2Int? _cell;
        private int _next;
        private int _nextLeaving;
        private bool _sending;
        private bool _landing;
        private int _drops;

        /// <summary>
        /// While a crossing is being sent, whether an object <paramref name="sqrDistance"/> from the body must wait for it:
        /// FishNet's own round over the grid objects reaches them in clumps. Something new close by never waits.
        /// </summary>
        public bool Holds(float sqrDistance) => !_sending && _next < _waiting.Count && sqrDistance >= AtOnceMetres * AtOnceMetres;

        /// <summary>Whether the client has, or is being sent, what is built on <paramref name="grid"/>.</summary>
        public bool IsNear(ShuttleGrid grid) => _grids.Contains(grid);

        /// <summary>Whether an object now out of reach may go this tick.</summary>
        public bool TakeDrop() => _sending || (_nextLeaving >= _leaving.Count && _drops++ < DropsPerTick);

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
            _landing = true;
            Tick(objects, viewer, position);
        }

        /// <summary>Once a network tick, for the body a client looks out from.</summary>
        public void Tick(ServerObjects objects, NetworkConnection viewer, Vector3 position)
        {
            Vector2Int cell = TileObserverConstants.GetHashGridCell(position);
            bool gridCame = _grids.Update(SceneRegistry<ShuttleGrid>.All, position);
            if (_cell != cell || gridCame)
            {
                _cell = cell;
                Collect(objects, viewer, position, cell);
            }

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

        private void Collect(ServerObjects objects, NetworkConnection viewer, Vector3 position, Vector2Int cell)
        {
            _waiting.Clear();
            _next = 0;
            _leaving.Clear();
            _nextLeaving = 0;
            foreach (NetworkObject candidate in objects.Spawned.Values)
            {
                // What sits in or on another object comes with it, but a moving grid's parts are sent like the station's.
                if (candidate == null || candidate.IsNested)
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
                Queue(candidate, (at - position).sqrMagnitude, observed, inReach);
            }

            _waiting.Sort((a, b) => a.SqrDistance.CompareTo(b.SqrDistance));
            _leaving.Sort((a, b) => b.SqrDistance.CompareTo(a.SqrDistance)); // The furthest goes first.
        }

        /// <summary>An object the client has but no longer reaches is queued to go, and the other way round to come.</summary>
        internal void Queue(NetworkObject candidate, float sqrDistance, bool observed, bool inReach)
        {
            if (inReach != observed)
                (observed ? _leaving : _waiting).Add((sqrDistance, candidate));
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
