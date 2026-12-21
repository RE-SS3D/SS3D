#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using FishNet;
using FishNet.Managing.Timing;
using SS3D.Attributes;
using Unity.Profiling;
using UnityEngine;

namespace SS3D.Core
{
    /// <summary>
    /// One clock for the fixed-rate world simulations (tech-debt P6.1). FishNet's <see cref="TimeManager.OnTick"/> drives
    /// it on every peer that has a network running, and it feeds named <see cref="SimulationChannel"/>s that fire at their
    /// own interval and keep the remainder, so a 5 Hz channel fires exactly five times a second on a 30 Hz tick.
    /// Channels that <see cref="SimulationChannel.PausedByWorldSuspension"/> stop while a
    /// <see cref="WorldSimSuspension"/> scope is open: the clock pauses channels, not systems.
    /// </summary>
    public static class SimulationClock
    {
        private static readonly Dictionary<string, SimulationChannel> Channels = new();
        private static readonly List<SimulationChannel> Order = new();
        private static TimeManager CachedTimeManager;

        /// <summary>Every channel, in the order they fire: by <see cref="SimulationChannel.Order"/>, then creation.</summary>
        public static IReadOnlyList<SimulationChannel> All => Order;

        /// <summary>
        /// Returns the channel called <paramref name="name"/>, creating it the first time. Every caller of one name must
        /// agree on its interval, pausing and order; a mismatch is a bug, so it throws. Channels fire by
        /// <paramref name="order"/>, lowest first, and those of one order as they were created: give an order only where one
        /// channel must run before another (the matter tick's stages, <c>MatterTick</c>).
        /// </summary>
        public static SimulationChannel GetOrCreate(string name, float intervalSeconds, bool pausedByWorldSuspension, int order = 0)
        {
            if (Channels.TryGetValue(name, out SimulationChannel existing))
            {
                if (!Mathf.Approximately(existing.IntervalSeconds, intervalSeconds) || existing.PausedByWorldSuspension != pausedByWorldSuspension
                    || existing.Order != order)
                {
                    throw new InvalidOperationException($"Simulation channel \"{name}\" already exists with a different interval, pausing or order");
                }

                return existing;
            }

            var channel = new SimulationChannel(name, intervalSeconds, pausedByWorldSuspension, order);
            Channels.Add(name, channel);
            int at = Order.Count;
            while (at > 0 && Order[at - 1].Order > order)
            {
                at--;
            }

            Order.Insert(at, channel);
            return channel;
        }

        /// <summary>Advances every channel by <paramref name="seconds"/>. The network tick calls this; tests call it directly.</summary>
        public static void Advance(double seconds)
        {
            bool suspended = WorldSimSuspension.IsSuspended;
            for (int i = 0; i < Order.Count; i++)
            {
                Order[i].Advance(seconds, suspended);
            }
        }

        /// <summary>Hooks the clock to the running <see cref="TimeManager"/>; subscribing to a channel calls this.</summary>
        internal static void EnsureAttached()
        {
            TimeManager timeManager = InstanceFinder.TimeManager;
            if (timeManager == CachedTimeManager)
            {
                return;
            }

            if (CachedTimeManager != null)
            {
                CachedTimeManager.OnTick -= HandleTick;
            }

            CachedTimeManager = timeManager;
            if (CachedTimeManager != null)
            {
                CachedTimeManager.OnTick += HandleTick;
            }
        }

        private static void HandleTick() => Advance(CachedTimeManager.TickDelta);

        /// <summary>
        /// Every subscriber is a session's: a subsystem on the hub, a device or a body. Each unsubscribes when it stops, so a
        /// session's end should find none; any left would tick into destroyed objects in the next session.
        /// </summary>
        [SessionReset(StateScope.Session)]
        private static int DropSubscribers()
        {
            int found = 0;
            foreach (SimulationChannel channel in Order)
            {
                found += channel.ClearSubscribers();
            }

            return found;
        }

        /// <summary>Enter Play Mode without a domain reload must not keep the last session's channels or subscribers.</summary>
        [SessionReset(StateScope.Domain)]
        private static int ResetForNewSession()
        {
            if (CachedTimeManager != null)
            {
                CachedTimeManager.OnTick -= HandleTick;
            }

            CachedTimeManager = null;
            Channels.Clear();
            Order.Clear();
            return 0;
        }
    }

    /// <summary>A fixed-rate stream of ticks from <see cref="SimulationClock"/>. Subscribers run newest first; don't depend on the order.</summary>
    public sealed class SimulationChannel
    {
        // Ticks are float sums of 1/30 s; without it, five of them can fall a hair short of 1/6 s and the fire slips a tick.
        private const double Epsilon = 1e-6;

        private readonly List<Action> _subscribers = new();
        private readonly List<ProfilerMarker> _subscriberMarkers = new();
        private readonly ProfilerMarker _marker;
        private double _elapsed;
        private bool _wasSuspended;

        internal SimulationChannel(string name, float intervalSeconds, bool pausedByWorldSuspension, int order = 0)
        {
            if (intervalSeconds <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(intervalSeconds), intervalSeconds, "must be positive");
            }

            Name = name;
            _marker = new ProfilerMarker($"SS3D.Clock.{name}");
            IntervalSeconds = intervalSeconds;
            PausedByWorldSuspension = pausedByWorldSuspension;
            Order = order;
        }

        public string Name { get; }

        /// <summary>Where it fires among the channels: lowest first, ties in creation order.</summary>
        public int Order { get; }

        public float IntervalSeconds { get; }

        /// <summary>True when an open <see cref="WorldSimSuspension"/> scope stops this channel.</summary>
        public bool PausedByWorldSuspension { get; }

        /// <summary>A pause owned by the channel's system (for example the atmos debug pause). Time doesn't build up while set.</summary>
        public bool Paused { get; set; }

        /// <summary>Times this channel has fired.</summary>
        public long TickCount { get; private set; }

        /// <summary>
        /// Wall-clock milliseconds spent in this channel's fires since it was created. Release builds have no profiler, so the
        /// server's <c>Server hitch</c> line diffs this per frame to name the channel a slow frame spent its time in.
        /// </summary>
        public double FireMs { get; private set; }

        /// <summary>Raised on the first advance after a world suspension that paused this channel closes, before it fires again.</summary>
        public event Action Resumed;

        /// <summary>Adds <paramref name="onTick"/> once; subscribing it again (a restarted server) is a no-op.</summary>
        public void Subscribe(Action onTick)
        {
            SimulationClock.EnsureAttached();
            if (!_subscribers.Contains(onTick))
            {
                _subscribers.Add(onTick);
                // By type, so the Profiler tells a channel's own cost from that of the devices that share its tick.
                _subscriberMarkers.Add(new ProfilerMarker($"SS3D.Tick.{onTick.Method.DeclaringType?.Name}"));
            }
        }

        public void Unsubscribe(Action onTick)
        {
            int index = _subscribers.IndexOf(onTick);
            if (index >= 0)
            {
                _subscribers.RemoveAt(index);
                _subscriberMarkers.RemoveAt(index);
            }
        }

        /// <summary>Removes every subscriber and returns how many there were (<see cref="SessionScope"/>'s session reset).</summary>
        internal int ClearSubscribers()
        {
            int count = _subscribers.Count;
            _subscribers.Clear();
            _subscriberMarkers.Clear();
            return count;
        }

        /// <summary>Drops the remainder, so the next tick is a full interval away (a system restarting its simulation).</summary>
        public void ResetPhase() => _elapsed = 0d;

        /// <summary>
        /// Fires one tick now, paused or not, and counts it (the map editor's admin step, map-editor-systems-views, Pause and step).
        /// Nothing fires while a world suspension holds this channel: devices may be despawning. Returns whether it fired.
        /// </summary>
        public bool Step()
        {
            if (PausedByWorldSuspension && WorldSimSuspension.IsSuspended)
            {
                return false;
            }

            TickCount++;
            Fire();
            return true;
        }

        internal void Advance(double seconds, bool worldSuspended)
        {
            if (PausedByWorldSuspension)
            {
                if (worldSuspended)
                {
                    _wasSuspended = true;
                    return;
                }

                if (_wasSuspended)
                {
                    _wasSuspended = false;
                    Resumed?.Invoke();
                }
            }

            if (Paused)
            {
                return;
            }

            _elapsed += seconds;
            while (_elapsed + Epsilon >= IntervalSeconds)
            {
                _elapsed -= IntervalSeconds;
                TickCount++;
                Fire();
            }
        }

        // The marker groups a fire's cost and GC allocations in the Profiler (tech-debt P6.2: a tick should allocate nothing).
        private void Fire()
        {
            using ProfilerMarker.AutoScope scope = _marker.Auto();
            long start = Stopwatch.GetTimestamp();
            // Backwards, so a subscriber may unsubscribe itself (or others) mid-fire without a per-tick copy.
            for (int i = _subscribers.Count - 1; i >= 0; i--)
            {
                if (i < _subscribers.Count)
                {
                    using ProfilerMarker.AutoScope subscriber = _subscriberMarkers[i].Auto();
                    _subscribers[i].Invoke();
                }
            }

            FireMs += (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency;
        }
    }
}
