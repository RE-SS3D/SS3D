using System.Collections.Generic;
using System.Diagnostics;
using FishNet.Managing;
using FishNet.Managing.Statistic;
using SS3D.Logging;
using Unity.Profiling;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Server counters a playtest's logs can be summed from (Documents/architecture/2026-12_body-network-state.md Decision 14):
    /// every <see cref="IntervalSeconds"/>, one <c>BodyNet</c> line: the bytes per second all bodies sent on each channel this
    /// effort owns and the milliseconds per second their updates took, the busiest body's share, and the server's whole traffic
    /// and physics time. One line a minute keeps the always-on server's log small (owner, 2026-12-03); a playtest's lines still
    /// sum. Budgets come from these, never from reading code.
    /// </summary>
    /// <remarks>
    /// FishNet 3 can't split a body's root <c>NetworkTransform</c>, <c>NetworkAnimator</c> and SyncVars out of the server's
    /// total, so only the channels this effort replaces them with are counted per body; Phase 2 puts every channel here.
    /// The physics time reads Unity's <c>Physics.Simulate</c> marker, which a release player may not record: the line says
    /// <c>n/a</c> then.
    /// </remarks>
    public static class BodyNetworkCounters
    {
        public const float IntervalSeconds = 60f;

        /// <summary>The per-body channels; Phase 2 adds the rest of the body's state.</summary>
        public enum Channel
        {
            RagdollPose,
        }

        private sealed class Tally
        {
            public string Name;
            public readonly long[] Bytes = new long[System.Enum.GetValues(typeof(Channel)).Length];
            public long UpdateTicks;
        }

        private static readonly Dictionary<Object, Tally> Bodies = new();
        private static readonly List<Object> Gone = new();
        private static float WindowStart = -1f;
        private static int LastFrame = -1;
        private static ulong ServerBytesIn;
        private static ulong ServerBytesOut;
        private static NetworkTraficStatistics Traffic;
        private static ProfilerRecorder PhysicsRecorder;
        private static bool PhysicsStarted;
        private static double PhysicsNs;

        /// <summary>Statics outlive a play session when domain reload is off.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Bodies.Clear();
            WindowStart = -1f;
            LastFrame = -1;
            ServerBytesIn = 0;
            ServerBytesOut = 0;
            Traffic = null;
            PhysicsNs = 0;
        }

        /// <summary>Server: <paramref name="bytes"/> sent for <paramref name="body"/> on <paramref name="channel"/>, all recipients together.</summary>
        public static void AddBytes(Object body, Channel channel, int bytes) => TallyFor(body).Bytes[(int)channel] += bytes;

        /// <summary>Server: time spent on <paramref name="body"/>'s updates, from <see cref="Stopwatch.GetTimestamp"/> differences.</summary>
        public static void AddUpdateTime(Object body, long stopwatchTicks) => TallyFor(body).UpdateTicks += stopwatchTicks;

        /// <summary>Server, once a frame from any body: samples physics time and logs when the window is up.</summary>
        public static void Tick(NetworkManager networkManager)
        {
            if (Time.frameCount == LastFrame)
            {
                return;
            }

            LastFrame = Time.frameCount;
            EnsureSources(networkManager);
            if (PhysicsRecorder.Valid)
            {
                PhysicsNs += PhysicsRecorder.LastValue;
            }

            if (WindowStart < 0f)
            {
                WindowStart = Time.unscaledTime;
                return;
            }

            float seconds = Time.unscaledTime - WindowStart;
            if (seconds < IntervalSeconds)
            {
                return;
            }

            Flush(seconds);
            WindowStart = Time.unscaledTime;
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
            if (Traffic == null && networkManager != null && networkManager.StatisticsManager != null)
            {
                Traffic = networkManager.StatisticsManager.NetworkTraffic;
                Traffic.SetUpdateServer(true);
                Traffic.OnServerNetworkTraffic += args =>
                {
                    ServerBytesIn += args.ToServerBytes;
                    ServerBytesOut += args.FromServerBytes;
                };
            }

            if (!PhysicsStarted)
            {
                PhysicsStarted = true;
                PhysicsRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Physics, "Physics.Simulate");
            }
        }

        private static void Flush(float seconds)
        {
            double msPerTick = 1000.0 / Stopwatch.Frequency;
            long poseBytes = 0;
            long updateTicks = 0;
            Tally busiest = null;
            Gone.Clear();
            foreach (KeyValuePair<Object, Tally> body in Bodies)
            {
                Tally tally = body.Value;
                poseBytes += tally.Bytes[(int)Channel.RagdollPose];
                updateTicks += tally.UpdateTicks;
                if (busiest == null || tally.Bytes[(int)Channel.RagdollPose] > busiest.Bytes[(int)Channel.RagdollPose])
                {
                    busiest = tally;
                }

                if (body.Key == null)
                {
                    Gone.Add(body.Key);
                }
            }

            string physics = PhysicsRecorder.Valid ? (PhysicsNs / 1e6 / seconds).ToString("F3") : "n/a";
            Log.Information(null, "BodyNet bodies={bodies} ragdollPoseBytesPerSec={pose} updateMsPerSec={update} busiest={busiest} "
                + "busiestPoseBytesPerSec={busiestPose} bytesInPerSec={in} bytesOutPerSec={out} physicsMsPerSec={physics}",
                Logs.ServerOnly, Bodies.Count, Mathf.RoundToInt(poseBytes / seconds), (updateTicks * msPerTick / seconds).ToString("F3"),
                busiest != null ? busiest.Name : "-",
                busiest != null ? Mathf.RoundToInt(busiest.Bytes[(int)Channel.RagdollPose] / seconds) : 0,
                Mathf.RoundToInt(ServerBytesIn / seconds), Mathf.RoundToInt(ServerBytesOut / seconds), physics);

            foreach (Tally tally in Bodies.Values)
            {
                System.Array.Clear(tally.Bytes, 0, tally.Bytes.Length);
                tally.UpdateTicks = 0;
            }

            foreach (Object body in Gone)
            {
                Bodies.Remove(body);
            }

            ServerBytesIn = 0;
            ServerBytesOut = 0;
            PhysicsNs = 0;
        }
    }
}
