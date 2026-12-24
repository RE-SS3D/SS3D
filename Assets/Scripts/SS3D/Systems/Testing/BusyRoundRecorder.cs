using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using Cysharp.Threading.Tasks;
using FishNet;
using FishNet.Managing.Timing;
using SS3D.Core;
using SS3D.Systems.PlayerControl;
using UnityEngine.Profiling;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Keeps every frame of this process for the busy round (Testing/performance/busy_round.py): when it ended, how long it
    /// took, its garbage collections, the managed heap, its time in network ticks, and for a long one the player-loop phases
    /// and simulation channels it went to. Times are UTC, so the server's frames line up with the client's marks on one machine.
    /// It holds everything in memory until <see cref="Save"/>, so writing files doesn't cost the run a frame.
    /// </summary>
    public sealed class BusyRoundRecorder
    {
        /// <summary>A frame at least this long says where it went.</summary>
        private const double DetailMs = 20d;
        /// <summary>A phase or channel under this isn't worth a line.</summary>
        private const double MinPartMs = 1d;
        private const int ExpectedFrames = 200_000;

        private readonly List<Frame> _frames = new(ExpectedFrames);
        private readonly List<(double At, string Label)> _marks = new();
        private readonly List<double> _channelTotals = new();
        private readonly double _utcAtStart = (DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds;
        private readonly long _clockAtStart = Stopwatch.GetTimestamp();
        private readonly CancellationTokenSource _stop = new();
        private readonly ClientFrameProbe.FrameWatcher _watcher;
        private TimeManager _time;
        private long _frameEnd;
        private long _tickStart;
        private long _tickTicks;
        private int _collections;
        private readonly string _name;

        private struct Frame
        {
            public double At;
            public float Ms;
            public float TickMs;
            public float HeapMb;
            public int Collections;
            public string Detail;
        }

        /// <summary>Records from now on, across scenes and sessions.</summary>
        public BusyRoundRecorder(string folder, string name)
        {
            Directory.CreateDirectory(folder);
            Folder = folder;
            _name = name;
            _watcher = CloseFrame;
            _frameEnd = Stopwatch.GetTimestamp();
            _collections = GC.CollectionCount(0);
            Loop(_stop.Token).Forget();
        }

        public string Folder { get; }

        public void Mark(string label) => _marks.Add((Now(), label));

        /// <summary>Stops, and writes the frames and marks, one tab-separated line each.</summary>
        public void Save()
        {
            _stop.Cancel();
            ClientFrameProbe.Watch(null);
            FollowTicks(null);
            StringBuilder text = new("at\tms\ttick\theap\tgc\tdetail\n");
            foreach (Frame f in _frames)
                text.Append(FormattableString.Invariant($"{f.At:F2}\t{f.Ms:F3}\t{f.TickMs:F2}\t{f.HeapMb:F1}\t{f.Collections}\t{f.Detail}\n"));
            File.WriteAllText(Path.Combine(Folder, _name + ".frames.tsv"), text.ToString());

            text.Clear().Append("at\tlabel\n");
            foreach ((double at, string label) in _marks)
                text.Append(at.ToString("F2", CultureInfo.InvariantCulture)).Append('\t').Append(label).Append('\n');
            File.WriteAllText(Path.Combine(Folder, _name + ".marks.tsv"), text.ToString());
        }

        private async UniTaskVoid Loop(CancellationToken stop)
        {
            while (!stop.IsCancellationRequested)
            {
                FollowTicks(InstanceFinder.TimeManager);

                // Before the game has its probe in (loading, joining) a frame still counts, without its phases.
                if (!ClientFrameProbe.Watch(_watcher))
                    CloseFrame(null, null);
                await UniTask.Yield(PlayerLoopTiming.Update);
            }
        }

        private double Now() => _utcAtStart + Ms(Stopwatch.GetTimestamp() - _clockAtStart);

        private static double Ms(long ticks) => ticks * 1000d / Stopwatch.Frequency;

        private void FollowTicks(TimeManager time)
        {
            if (time == _time)
                return;

            if (_time != null)
            {
                _time.OnPreTick -= StartTick;
                _time.OnPostTick -= EndTick;
            }

            _time = time;
            if (_time != null)
            {
                _time.OnPreTick += StartTick;
                _time.OnPostTick += EndTick;
            }
        }

        private void StartTick() => _tickStart = Stopwatch.GetTimestamp();

        // Joining mid-tick gives an end without a start.
        private void EndTick()
        {
            if (_tickStart != 0)
                _tickTicks += Stopwatch.GetTimestamp() - _tickStart;
            _tickStart = 0;
        }

        private void CloseFrame(IReadOnlyList<string> phases, long[] phaseTicks)
        {
            long now = Stopwatch.GetTimestamp();
            int collections = GC.CollectionCount(0);
            double ms = Ms(now - _frameEnd);
            _frames.Add(new Frame
            {
                At = Now(),
                Ms = (float)ms,
                TickMs = (float)Ms(_tickTicks),
                HeapMb = Profiler.GetMonoUsedSizeLong() / (1024f * 1024f),
                Collections = collections - _collections,
                Detail = Describe(ms, phases, phaseTicks),
            });
            _frameEnd = now;
            _tickTicks = 0;
            _collections = collections;
        }

        /// <summary><c>Update.ScriptRunBehaviourUpdate=41.2|tick:atmos=12.0</c>, empty for a short frame.</summary>
        private string Describe(double frameMs, IReadOnlyList<string> phases, long[] phaseTicks)
        {
            StringBuilder text = frameMs >= DetailMs ? new StringBuilder() : null;
            for (int i = 0; text != null && phases != null && i < phases.Count; i++)
                Append(text, phases[i], Ms(phaseTicks[i]));

            IReadOnlyList<SimulationChannel> channels = SimulationClock.All;
            for (int i = 0; i < channels.Count; i++)
            {
                if (_channelTotals.Count <= i)
                    _channelTotals.Add(channels[i].FireMs);

                double total = channels[i].FireMs;
                Append(text, "tick:" + channels[i].Name, total - _channelTotals[i]);
                _channelTotals[i] = total;
            }

            return text?.ToString() ?? string.Empty;
        }

        private static void Append(StringBuilder text, string name, double ms)
        {
            if (text != null && ms >= MinPartMs)
                text.Append(text.Length > 0 ? "|" : string.Empty).Append(name).Append('=').Append(ms.ToString("F1", CultureInfo.InvariantCulture));
        }
    }
}
