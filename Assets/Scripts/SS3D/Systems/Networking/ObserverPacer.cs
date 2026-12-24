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
    /// </summary>
    public sealed class ObserverPacer
    {
        /// <summary>Objects shown a tick: a client spends about 0.7 ms on each, so ~8 ms of one of its frames.</summary>
        public const int ObjectsPerTick = 12;

        /// <summary>A longer queue goes faster, to be through within this many ticks (2 s): a teleport is owed a whole new window.</summary>
        public const int MostTicks = 60;

        /// <summary>Objects dropped a tick; the rest are asked about again on FishNet's next round, a second or two on.</summary>
        public const int DropsPerTick = 12;

        /// <summary>Nearer than this is sent at once: after a teleport the body must not stand in an empty room (metres).</summary>
        public const float AtOnceMetres = 12f;

        private readonly List<(float SqrDistance, NetworkObject Object)> _waiting = new();
        private readonly List<NetworkObject> _slice = new();
        private readonly NearGrids _grids = new();
        private Vector2Int? _cell;
        private int _next;
        private bool _sending;
        private int _drops;

        /// <summary>
        /// While a crossing is being sent, whether an object <paramref name="sqrDistance"/> from the body must wait for it:
        /// FishNet's own round over the grid objects reaches them in clumps. Something new close by never waits.
        /// </summary>
        public bool Holds(float sqrDistance) => !_sending && _next < _waiting.Count && sqrDistance >= AtOnceMetres * AtOnceMetres;

        /// <summary>Whether the client has, or is being sent, what is built on <paramref name="grid"/>.</summary>
        public bool IsNear(ShuttleGrid grid) => _grids.Contains(grid);

        /// <summary>Whether an object now out of reach may go this tick.</summary>
        public bool TakeDrop() => _drops++ < DropsPerTick;

        /// <summary>
        /// The client looks out from this body from now on: it joined, respawned, died or came back. What stands close by is
        /// sent at once and the rest of the station near it as a crossing is: all together it was 4,000 to 6,000 objects on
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
            Tick(objects, viewer, position);
        }

        /// <summary>Once a network tick, for the body a client looks out from.</summary>
        public void Tick(ServerObjects objects, NetworkConnection viewer, Vector3 position)
        {
            _drops = 0;
            Vector2Int cell = TileObserverConstants.GetHashGridCell(position);
            bool gridCame = _grids.Update(SceneRegistry<ShuttleGrid>.All, position);
            if (_cell != cell || gridCame)
            {
                _cell = cell;
                Collect(objects, viewer, position, cell);
            }

            if (_next >= _waiting.Count)
                return;

            _slice.Clear();
            int end = SliceEnd(_waiting, _next);
            for (; _next < end; _next++)
            {
                if (_waiting[_next].Object != null && _waiting[_next].Object.IsSpawned)
                    _slice.Add(_waiting[_next].Object);
            }

            _sending = true;
            try
            {
                objects.RebuildObservers(_slice, viewer);
            }
            finally
            {
                _sending = false;
            }

            if (_next >= _waiting.Count)
                _waiting.Clear();
        }

        /// <summary>Where the tick's share of <paramref name="sorted"/> (nearest first) that starts at <paramref name="from"/> ends.</summary>
        public static int SliceEnd<T>(IReadOnlyList<(float SqrDistance, T Object)> sorted, int from)
        {
            int share = Math.Max(ObjectsPerTick, (sorted.Count + MostTicks - 1) / MostTicks);
            int end = Math.Min(from + share, sorted.Count);
            while (end < sorted.Count && sorted[end].SqrDistance < AtOnceMetres * AtOnceMetres)
                end++;
            return end;
        }

        // The order FishNet spawns in: an object before those in it, then by initialize order.
        private static int RootsFirst(NetworkObject a, NetworkObject b) =>
            a.IsNested != b.IsNested ? a.IsNested.CompareTo(b.IsNested) : a.GetInitializeOrder().CompareTo(b.GetInitializeOrder());

        private void Collect(ServerObjects objects, NetworkConnection viewer, Vector3 position, Vector2Int cell)
        {
            _waiting.Clear();
            _next = 0;
            foreach (NetworkObject candidate in objects.Spawned.Values)
            {
                // What sits in or on another object comes with it, but a moving grid's parts are sent like the station's.
                if (candidate == null || candidate.IsNested || candidate.Observers.Contains(viewer))
                    continue;

                NetworkBehaviour parent = candidate.RuntimeParentNetworkBehaviour;
                ShuttleGrid grid = parent as ShuttleGrid;
                if (parent != null && grid == null)
                    continue;

                Vector3 at = candidate.transform.position;
                if (grid != null
                    ? _grids.Contains(grid)
                    : HysteresisGridCondition.IsObserved(cell, TileObserverConstants.GetHashGridCell(at), currentlyObserved: false))
                    _waiting.Add(((at - position).sqrMagnitude, candidate));
            }

            _waiting.Sort((a, b) => a.SqrDistance.CompareTo(b.SqrDistance));
        }
    }
}
