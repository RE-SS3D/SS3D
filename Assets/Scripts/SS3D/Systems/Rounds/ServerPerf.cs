using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Cysharp.Threading.Tasks;
using FishNet.Managing.Timing;
using SS3D.Core;
using SS3D.Logging;
using SS3D.Systems.PlayerControl;
using UnityEngine;
using UnityEngine.Profiling;

namespace SS3D.Systems.Rounds
{
    /// <summary>
    /// Server performance lines for reading a playtest back: once a minute a <c>ServerPerf</c> line (fps, slowest 5%
    /// of frames, slowest frame, hitches, ticks missed against the tick rate, GC, heap, clients), and in a player build a
    /// <c>Server hitch</c> line when a frame takes <see cref="ServerPerfWindow.HitchMs"/> or more, at most one per
    /// <see cref="HitchLogSeconds"/> and for the slowest hitch since the last line (<see cref="HitchLogGate"/>), with how
    /// long ago it was, so lag a player reports has a timestamp to match. The hitch line names where the frame
    /// went: its three slowest player-loop phases and GCs (<see cref="ClientFrameProbe"/>), then the time inside network
    /// ticks and the slowest simulation channels in them (<see cref="ServerTickStages"/>). Each <c>ServerPerf</c> line is
    /// followed by the minute's bandwidth lines (<see cref="ServerNetTraffic"/>).
    /// </summary>
    internal sealed class ServerPerf
    {
        private const float PerfIntervalSeconds = 60f;
        private const float HitchLogSeconds = 5f;

        private readonly ServerPerfWindow _perfWindow = new();
        private readonly ServerTickStages _tickStages = new();
        private readonly HitchLogGate _hitchLog = new(HitchLogSeconds);
        private readonly ServerNetTraffic _netTraffic = new();
        private readonly RoundSubSystem _round;
        private CancellationTokenSource _perfCts;
        private TimeManager _perfTimeManager;
        private bool _probeInstalled;
        private string _phaseBreakdown;
        private long _tickStart;

        public ServerPerf(RoundSubSystem round) => _round = round;

        /// <summary>Server only.</summary>
        public void Start()
        {
            _perfTimeManager = _round.NetworkManager.TimeManager;
            _perfTimeManager.OnTick += CountPerfTick;
            _perfTimeManager.OnPreTick += StartTickTiming;
            _perfTimeManager.OnPostTick += EndTickTiming;
            _netTraffic.Start(_round.NetworkManager);

            // The editor has the profiler and doesn't log hitches; a host's client skips its own probe (PlayerSubSystem).
            if (!UnityEngine.Application.isEditor)
            {
                ClientFrameProbe.Install(null, KeepPhaseBreakdown);
                _probeInstalled = true;
            }

            _perfCts = new CancellationTokenSource();
            PerfLoop(_perfCts.Token).Forget();
        }

        public void Stop()
        {
            if (_perfTimeManager != null)
            {
                _perfTimeManager.OnTick -= CountPerfTick;
                _perfTimeManager.OnPreTick -= StartTickTiming;
                _perfTimeManager.OnPostTick -= EndTickTiming;
                _perfTimeManager = null;
            }

            _netTraffic.Stop();

            if (_probeInstalled)
            {
                ClientFrameProbe.Uninstall();
                _probeInstalled = false;
            }

            _perfCts?.Cancel();
            _perfCts?.Dispose();
            _perfCts = null;
        }

        private void CountPerfTick() => _perfWindow.AddTick();

        private void StartTickTiming() => _tickStart = Stopwatch.GetTimestamp();

        // A post-tick without its pre-tick (subscribed mid-tick at boot) would count from timestamp 0: "tick 3583367730 ms".
        private void EndTickTiming()
        {
            if (_tickStart == 0)
            {
                return;
            }

            _tickStages.AddTickMs((Stopwatch.GetTimestamp() - _tickStart) * 1000d / Stopwatch.Frequency);
            _tickStart = 0;
        }

        // The probe closes a frame at the start of the next one, before this frame's PerfLoop step reads it.
        private void KeepPhaseBreakdown(float frameMs, string breakdown) => _phaseBreakdown = breakdown;

        // Ticks run in script Update after PerfLoop's UniTask step, so this closes the frame PerfLoop is reading (as AddTick does).
        private void CloseTickFrame()
        {
            IReadOnlyList<SimulationChannel> channels = SimulationClock.All;
            for (int i = 0; i < channels.Count; i++)
            {
                _tickStages.RecordChannel(i, channels[i].Name, channels[i].FireMs);
            }

            _tickStages.CloseFrame();
        }

        private async UniTaskVoid PerfLoop(CancellationToken cancellationToken)
        {
            float windowStart = Time.realtimeSinceStartup;
            int gcAtStart = GC.CollectionCount(0);
            bool logHitches = !UnityEngine.Application.isEditor;

            while (!cancellationToken.IsCancellationRequested)
            {
                if (await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken).SuppressCancellationThrow())
                {
                    return;
                }

                float delta = Time.unscaledDeltaTime;
                _perfWindow.AddFrame(delta);
                CloseTickFrame();
                string phases = _phaseBreakdown;
                _phaseBreakdown = null;
                float now = Time.realtimeSinceStartup;

                if (logHitches)
                {
                    if (delta * 1000f >= ServerPerfWindow.HitchMs)
                    {
                        _hitchLog.Add(now, delta * 1000f,
                            $"{phases ?? "phases unknown"}; {_tickStages.Describe()}, round {_round.RoundId} {_round.CurrentRoundState}");
                    }

                    if (_hitchLog.TryTake(now, out HitchLogGate.Line hitch))
                    {
                        Log.Warning(_round, "Server hitch {frameMs:F0} ms {secondsAgo:F1} s ago ({hitches} hitches since the last line, the slowest shown): {detail}",
                            Logs.ServerOnly, hitch.FrameMs, hitch.SecondsAgo, hitch.Hitches, hitch.Detail);
                    }
                }

                if (now - windowStart < PerfIntervalSeconds)
                {
                    continue;
                }

                ServerPerfWindow.Summary summary = _perfWindow.Summarise(_perfTimeManager != null ? _perfTimeManager.TickRate : 0);
                int gcNow = GC.CollectionCount(0);
                Log.Information(_round,
                    "ServerPerf fps={fps:F1} frames={frames} p95Ms={p95Ms:F1} maxMs={maxMs:F0} hitches={hitches} ticks={ticks} tickDeficit={tickDeficit} " +
                    "multiTickFrames={multiTickFrames} maxTicksInFrame={maxTicksInFrame} gc0={gc0} heapMb={heapMb:F0} clients={clients} round={roundId} state={state}",
                    Logs.ServerOnly, summary.Fps, _perfWindow.Frames, summary.P95Ms, summary.MaxMs, summary.Hitches, summary.Ticks, summary.TickDeficit,
                    summary.MultiTickFrames, summary.MaxTicksInFrame,
                    gcNow - gcAtStart, Profiler.GetMonoUsedSizeLong() / (1024d * 1024d), _round.ServerManager.Clients.Count,
                    _round.RoundId, _round.CurrentRoundState);

                _netTraffic.Flush(_round, now - windowStart);

                _perfWindow.Clear();
                windowStart = now;
                gcAtStart = gcNow;
            }
        }
    }
}
