using System.Collections.Generic;
using System.Diagnostics;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Managing.Statistic;
using FishNet.Object;
using SS3D.Logging;
using Unity.Profiling;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Server counters a playtest's logs can be summed from (Documents/architecture/2026-12_body-network-state.md Decision 14):
    /// every <see cref="IntervalSeconds"/>, one <c>BodyNet body</c> line per body with the bytes per second it sent on each
    /// channel this effort owns and the milliseconds per second its body updates took, and one <c>BodyNet server</c> line with
    /// the server's whole traffic and its physics time. Budgets come from these, never from reading code.
    /// </summary>
    /// <remarks>
    /// FishNet 3 can't split a body's <c>NetworkAnimator</c> out of the server's total, so only the channels this effort
    /// replaced the old ones with are counted per body (the pose and the motion; the events are a few bytes each).
    /// The physics time reads Unity's <c>Physics.Simulate</c> marker, which a release player may not record: the line says
    /// <c>n/a</c> then.
    /// </remarks>
    public static class BodyNetworkCounters
    {
        public const float IntervalSeconds = 10f;

        /// <summary>The per-body channels; Phase 2 adds the rest of the body's state.</summary>
        public enum Channel
        {
            RagdollPose,
            Motion,
        }

        private sealed class Tally
        {
            public string Name;
            public readonly long[] Bytes = new long[System.Enum.GetValues(typeof(Channel)).Length];
            public long UpdateTicks;
        }

        private static readonly Dictionary<Object, Tally> Bodies = new();
        private static readonly List<Object> Gone = new();
        private static float _windowStart = -1f;
        private static int _lastFrame = -1;
        private static ulong _serverBytesIn;
        private static ulong _serverBytesOut;
        private static NetworkTraficStatistics _traffic;
        private static ProfilerRecorder _physics;
        private static bool _physicsStarted;
        private static double _physicsNs;

        /// <summary>Statics outlive a play session when domain reload is off.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Bodies.Clear();
            _windowStart = -1f;
            _lastFrame = -1;
            _serverBytesIn = 0;
            _serverBytesOut = 0;
            _traffic = null;
            _physicsNs = 0;
        }

        /// <summary>Server: <paramref name="bytes"/> sent for <paramref name="body"/> on <paramref name="channel"/>, all recipients together.</summary>
        public static void AddBytes(Object body, Channel channel, int bytes) => TallyFor(body).Bytes[(int)channel] += bytes;

        /// <summary>Server: how many remote peers a send to <paramref name="body"/>'s observers reaches.</summary>
        public static int Recipients(NetworkBehaviour body, bool excludeOwner)
        {
            int recipients = 0;
            foreach (NetworkConnection observer in body.Observers)
            {
                if (!observer.IsLocalClient && !(excludeOwner && observer == body.Owner))
                {
                    recipients++;
                }
            }

            return recipients;
        }

        /// <summary>Server: time spent on <paramref name="body"/>'s updates, from <see cref="Stopwatch.GetTimestamp"/> differences.</summary>
        public static void AddUpdateTime(Object body, long stopwatchTicks) => TallyFor(body).UpdateTicks += stopwatchTicks;

        /// <summary>Server, once a frame from any body: samples physics time and logs when the window is up.</summary>
        public static void Tick(NetworkManager networkManager)
        {
            if (Time.frameCount == _lastFrame)
            {
                return;
            }

            _lastFrame = Time.frameCount;
            EnsureSources(networkManager);
            if (_physics.Valid)
            {
                _physicsNs += _physics.LastValue;
            }

            if (_windowStart < 0f)
            {
                _windowStart = Time.unscaledTime;
                return;
            }

            float seconds = Time.unscaledTime - _windowStart;
            if (seconds < IntervalSeconds)
            {
                return;
            }

            Flush(seconds);
            _windowStart = Time.unscaledTime;
        }

        private static Tally TallyFor(Object body)
        {
            if (!Bodies.TryGetValue(body, out Tally tally))
            {
                tally = new Tally { Name = body != null ? body.name : "?" };
                Bodies.Add(body, tally);
            }

            return tally;
        }

        private static void EnsureSources(NetworkManager networkManager)
        {
            if (_traffic == null && networkManager != null && networkManager.StatisticsManager != null)
            {
                _traffic = networkManager.StatisticsManager.NetworkTraffic;
                _traffic.SetUpdateServer(true);
                _traffic.OnServerNetworkTraffic += args =>
                {
                    _serverBytesIn += args.ToServerBytes;
                    _serverBytesOut += args.FromServerBytes;
                };
            }

            if (!_physicsStarted)
            {
                _physicsStarted = true;
                _physics = ProfilerRecorder.StartNew(ProfilerCategory.Physics, "Physics.Simulate");
            }
        }

        private static void Flush(float seconds)
        {
            double msPerTick = 1000.0 / Stopwatch.Frequency;
            Gone.Clear();
            foreach (KeyValuePair<Object, Tally> body in Bodies)
            {
                Tally tally = body.Value;
                Log.Information(body.Key, "BodyNet body={body} ragdollPoseBytesPerSec={pose} motionBytesPerSec={motion} updateMsPerSec={update}",
                    Logs.ServerOnly, tally.Name, Mathf.RoundToInt(tally.Bytes[(int)Channel.RagdollPose] / seconds),
                    Mathf.RoundToInt(tally.Bytes[(int)Channel.Motion] / seconds),
                    (tally.UpdateTicks * msPerTick / seconds).ToString("F3"));
                System.Array.Clear(tally.Bytes, 0, tally.Bytes.Length);
                tally.UpdateTicks = 0;
                if (body.Key == null)
                {
                    Gone.Add(body.Key);
                }
            }

            foreach (Object body in Gone)
            {
                Bodies.Remove(body);
            }

            string physics = _physics.Valid ? (_physicsNs / 1e6 / seconds).ToString("F3") : "n/a";
            Log.Information(null, "BodyNet server bodies={bodies} bytesInPerSec={in} bytesOutPerSec={out} physicsMsPerSec={physics}",
                Logs.ServerOnly, Bodies.Count, Mathf.RoundToInt(_serverBytesIn / seconds), Mathf.RoundToInt(_serverBytesOut / seconds), physics);
            _serverBytesIn = 0;
            _serverBytesOut = 0;
            _physicsNs = 0;
        }
    }
}
