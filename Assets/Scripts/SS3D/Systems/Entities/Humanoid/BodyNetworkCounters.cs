#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using System.Diagnostics;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Managing.Statistic;
using FishNet.Object;
using SS3D.Attributes;
using SS3D.Logging;
using Unity.Profiling;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Server counters a playtest's logs can be summed from (Documents/architecture/systems/body-network.md Decision 14):
    /// every <see cref="IntervalSeconds"/>, one <c>BodyNet</c> line: the bytes per second all bodies sent on each channel this
    /// effort owns and the milliseconds per second their updates took, the busiest body's share, and the server's whole traffic
    /// and physics time. One line a minute keeps the always-on server's log small (owner, 2026-12-03); a playtest's lines still
    /// sum. Budgets come from these, never from reading code.
    /// </summary>
    /// <remarks>
    /// Only the continuous channels are counted per body (the pose and the motion); the events are a few bytes each, and
    /// since slice S5 a body sends nothing else of its motion.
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
        private static float WindowStart = -1f;
        private static int LastFrame = -1;
        private static ulong ServerBytesIn;
        private static ulong ServerBytesOut;
        private static NetworkTrafficStatistics Traffic;
        private static ProfilerRecorder PhysicsRecorder;
        private static bool PhysicsStarted;
        private static double PhysicsNs;

        /// <summary>The next telemetry window would drop despawned bodies; a round's end drops them at once.</summary>
        [SessionReset(StateScope.Round, ResetExpect.Clears, Reason = "despawned bodies wait for the next telemetry window")]
        private static int DropDespawnedBodies()
        {
            Gone.Clear();
            foreach (Object body in Bodies.Keys)
            {
                if (body == null)
                {
                    Gone.Add(body);
                }
            }

            foreach (Object body in Gone)
            {
                Bodies.Remove(body);
            }

            int found = Gone.Count;
            Gone.Clear();
            return found;
        }

        /// <summary>Statics outlive a play session when domain reload is off.</summary>
        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            Bodies.Clear();
            WindowStart = -1f;
            LastFrame = -1;
            ServerBytesIn = 0;
            ServerBytesOut = 0;
            Traffic = null;
            PhysicsNs = 0;
            return 0;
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

        // Keyed by NetworkObject: a body's timeline and its ragdoll both report, and per component one human
        // counted as two bodies once it first went limp (2026-12-10 playtest).
        private static Tally TallyFor(Object body)
        {
            if (body is NetworkBehaviour behaviour && behaviour.NetworkObject != null)
            {
                body = behaviour.NetworkObject;
            }

            if (!Bodies.TryGetValue(body, out Tally tally))
            {
                tally = new Tally { Name = body != null ? body.name : "?" };
                Bodies.Add(body, tally);
            }

            return tally;
        }

        private static void EnsureSources(NetworkManager networkManager)
        {
            // Boot.unity's StatisticsManager enables traffic statistics in every build (FishNet 4 turns them off by default).
            if (Traffic == null && networkManager != null && networkManager.StatisticsManager != null
                && networkManager.StatisticsManager.TryGetNetworkTrafficStatistics(out Traffic))
            {
                Traffic.SetUpdateServer(true);
                Traffic.OnNetworkTraffic += (_, server, _) =>
                {
                    ServerBytesIn += server.InboundBytes;
                    ServerBytesOut += server.OutboundBytes;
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
            long motionBytes = 0;
            long updateTicks = 0;
            Tally busiest = null;
            Gone.Clear();
            foreach (KeyValuePair<Object, Tally> body in Bodies)
            {
                Tally tally = body.Value;
                poseBytes += tally.Bytes[(int)Channel.RagdollPose];
                motionBytes += tally.Bytes[(int)Channel.Motion];
                updateTicks += tally.UpdateTicks;
                if (busiest == null || Total(tally) > Total(busiest))
                {
                    busiest = tally;
                }

                if (body.Key == null)
                {
                    Gone.Add(body.Key);
                }
            }

            string physics = PhysicsRecorder.Valid ? (PhysicsNs / 1e6 / seconds).ToString("F3") : "n/a";
            Log.Information(null, "BodyNet bodies={bodies} ragdollPoseBytesPerSec={pose} motionBytesPerSec={motion} "
                + "updateMsPerSec={update} busiest={busiest} busiestBytesPerSec={busiestBytes} bytesInPerSec={in} "
                + "bytesOutPerSec={out} physicsMsPerSec={physics}",
                Logs.ServerOnly, Bodies.Count, Mathf.RoundToInt(poseBytes / seconds), Mathf.RoundToInt(motionBytes / seconds),
                (updateTicks * msPerTick / seconds).ToString("F3"), busiest != null ? busiest.Name : "-",
                busiest != null ? Mathf.RoundToInt(Total(busiest) / seconds) : 0,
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

            // Held to the next flush, the list kept the last minute's despawned bodies alive.
            Gone.Clear();

            ServerBytesIn = 0;
            ServerBytesOut = 0;
            PhysicsNs = 0;
        }

        private static long Total(Tally tally)
        {
            long total = 0;
            foreach (long bytes in tally.Bytes)
            {
                total += bytes;
            }

            return total;
        }
    }
}
