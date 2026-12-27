using System;
using System.Diagnostics;
using System.Threading;
using Cysharp.Threading.Tasks;
using FishNet.Connection;
using SS3D.Core;
using SS3D.Logging;
using SS3D.Systems.Entities;
using SS3D.Systems.PlayerControl.Messages;
using UnityEngine;
using UnityEngine.Profiling;

namespace SS3D.Systems.PlayerControl
{
    /// <summary>
    /// Every remote client reports once a minute (<see cref="ClientHealthReport"/>): frame rate, hitches, round trip,
    /// exceptions, garbage collections, managed heap, average processor and graphics time per frame
    /// (<see cref="ClientFrameTimings"/>), and the player-loop phase its slowest frame spent longest in
    /// (<see cref="ClientFrameProbe"/>) with, when that frame was a hitch, its fuller breakdown including the time in network
    /// ticks, and the share of the minute it spent in the round. A few seconds after joining, and
    /// after each change, it also sends its hardware and display settings (<see cref="ClientSystemReport"/>). The
    /// server logs one <c>ClientHealth</c> line per report and one <c>ClientSystem</c> line per system report, with the
    /// player's ckey.
    /// A player build also writes a <c>Client hitch</c> line to its own log for a frame of
    /// <see cref="ClientFrameWindow.HitchMs"/> or more, with its three slowest phases and network-tick time, at most one per
    /// <see cref="ClientHitchLogSeconds"/> and for the slowest hitch since the last line (<see cref="HitchLogGate"/>).
    /// Each minute's heap also feeds the leak tripwire (<c>PlayerSubSystem.ClientHeap.cs</c>).
    /// </summary>
    public sealed partial class PlayerSubSystem
    {
        private const float ClientHealthIntervalSeconds = 60f;

        /// <summary>How often the client checks whether it is in the round, for the report's in-round share.</summary>
        private const float InRoundSampleSeconds = 1f;
        private const float ClientHitchLogSeconds = 5f;

        /// <summary>Longest phase name the server logs; the client sends it, so the server bounds it.</summary>
        private const int MaxPhaseNameLength = 96;

        /// <summary>Longest slowest-frame breakdown the server logs: three phase names and their times, GCs and tick time.</summary>
        private const int MaxBreakdownLength = 400;

        /// <summary>Longest hardware or setting name the server logs from a <see cref="ClientSystemReport"/>.</summary>
        private const int MaxSystemFieldLength = 128;

        private readonly ClientFrameWindow _clientFrames = new();
        private readonly ClientFrameTimings _clientTimings = new();
        private CancellationTokenSource _clientHealthCts;
        private readonly HitchLogGate _clientHitchLog = new(ClientHitchLogSeconds);
        private bool _logClientHitches;
        private long _clientTickStart;
        private long _clientTickTicks;

        public override void OnStartClient()
        {
            base.OnStartClient();

            // The host's own client shares the server's frames, which ServerPerf already reports.
            if (IsServerInitialized)
            {
                return;
            }

            _clientFrames.Clear();
            _clientTimings.Clear();
            _clientTickTicks = 0;
            _heapTripwire.Reset();
            _heapCensusAtTrip = null;
            TimeManager.OnPreTick += StartClientTick;
            TimeManager.OnPostTick += EndClientTick;
            TimeManager.OnUpdate += _clientTimings.Capture;
            _logClientHitches = !UnityEngine.Application.isEditor;
            ClientFrameProbe.Install(_clientFrames, _logClientHitches ? AddClientHitch : null, TakeClientTickMs);
            _clientHealthCts = new CancellationTokenSource();
            ClientHealthLoop(_clientHealthCts.Token).Forget();
        }

        public override void OnStopClient()
        {
            if (_clientHealthCts != null)
            {
                ClientFrameProbe.Uninstall();
                if (TimeManager != null)
                {
                    TimeManager.OnPreTick -= StartClientTick;
                    TimeManager.OnPostTick -= EndClientTick;
                    TimeManager.OnUpdate -= _clientTimings.Capture;
                }
            }

            _clientHealthCts?.Cancel();
            _clientHealthCts?.Dispose();
            _clientHealthCts = null;
            base.OnStopClient();
        }

        private void StartClientTick() => _clientTickStart = Stopwatch.GetTimestamp();

        private void EndClientTick() => _clientTickTicks += Stopwatch.GetTimestamp() - _clientTickStart;

        /// <summary>The probe's once-a-frame read: network-tick time since the last read.</summary>
        private double TakeClientTickMs()
        {
            double ms = _clientTickTicks * 1000d / Stopwatch.Frequency;
            _clientTickTicks = 0;
            return ms;
        }

        private void AddClientHitch(float frameMs, string breakdown)
        {
            _clientHitchLog.Add(Time.realtimeSinceStartup, frameMs, breakdown);
            LogClientHitchIfDue();
        }

        /// <summary>Also called once a second, so a held-back hitch is written once the interval is up.</summary>
        private void LogClientHitchIfDue()
        {
            if (_logClientHitches && _clientHitchLog.TryTake(Time.realtimeSinceStartup, out HitchLogGate.Line hitch))
            {
                Log.Warning(this, "Client hitch {frameMs:F0} ms {secondsAgo:F1} s ago ({hitches} hitches since the last line, the slowest shown): {breakdown}",
                    Logs.ClientOnly, hitch.FrameMs, hitch.SecondsAgo, hitch.Hitches, hitch.Detail);
            }
        }

        private async UniTaskVoid ClientHealthLoop(CancellationToken cancellationToken)
        {
            int exceptionsAtStart = RuntimeLogHandler.TotalExceptions;
            ClientSystemWatch systemWatch = new();

            while (!cancellationToken.IsCancellationRequested)
            {
                int samples = 0;
                int inRoundSamples = 0;
                float windowStart = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - windowStart < ClientHealthIntervalSeconds)
                {
                    if (await UniTask.Delay(TimeSpan.FromSeconds(InRoundSampleSeconds), DelayType.Realtime, PlayerLoopTiming.Update, cancellationToken)
                            .SuppressCancellationThrow())
                    {
                        return;
                    }

                    samples++;
                    LogClientHitchIfDue();
                    ClientSystemReport system = ClientSystemProbe.Read();
                    if (ClientManager.Started && systemWatch.ShouldSend(system, Time.realtimeSinceStartup))
                    {
                        ClientManager.Broadcast(system);
                    }

                    if (IsLocalPlayerInRound())
                    {
                        inRoundSamples++;
                    }
                }

                if (!ClientManager.Started || _clientFrames.Frames == 0)
                {
                    continue;
                }

                ClientFrameWindow.Summary frames = _clientFrames.Summarise();
                ClientFrameTimings.Summary timings = _clientTimings.Summarise();
                int exceptions = RuntimeLogHandler.TotalExceptions;
                float heapMb = Profiler.GetMonoUsedSizeLong() / (1024f * 1024f);
                ClientManager.Broadcast(new ClientHealthReport
                {
                    Fps = frames.Fps,
                    P95FrameMs = frames.P95Ms,
                    MaxFrameMs = frames.MaxMs,
                    RoundTripMs = (int)TimeManager.RoundTripTime,
                    Exceptions = exceptions - exceptionsAtStart,
                    Hitches = frames.Hitches,
                    GcCollections = frames.GcCollections,
                    HeapMb = heapMb,
                    WorstPhase = frames.WorstPhase,
                    WorstPhaseMs = frames.WorstPhaseMs,
                    WorstGcCollections = frames.WorstGcCollections,
                    WorstBreakdown = frames.WorstBreakdown,
                    InRound = samples > 0 ? (float)inRoundSamples / samples : 0f,
                    MainThreadMs = timings.MainThreadMs,
                    PresentWaitMs = timings.PresentWaitMs,
                    RenderThreadMs = timings.RenderThreadMs,
                    GpuMs = timings.GpuMs,
                });

                _clientFrames.Clear();
                _clientTimings.Clear();
                exceptionsAtStart = exceptions;
                WatchClientHeap(heapMb, frames.Fps);
            }
        }

        /// <summary>
        /// The local player controls an entity: a body, or a ghost after death or from Observe. Both render the
        /// station; the lobby does not.
        /// </summary>
        private bool IsLocalPlayerInRound() =>
            SubSystems.TryGet(out EntitySubSystem entities) && entities.TryGetSpawnedEntity(ClientManager.Connection, out _);

        private void ProcessClientHealthReport(NetworkConnection conn, ClientHealthReport report, FishNet.Transporting.Channel channel)
        {
            string worstPhase = Clip(report.WorstPhase, MaxPhaseNameLength);
            Log.Information(this,
                "ClientHealth {ckey} fps={fps:F1} p95Ms={p95Ms:F1} maxMs={maxMs:F0} hitches={hitches} rttMs={rttMs} exceptions={exceptions} " +
                "gc={gc} heapMb={heapMb:F0} worstPhase={worstPhase} worstPhaseMs={worstPhaseMs:F0} worstGc={worstGc} inRound={inRound:F2} " +
                "mainMs={mainMs:F1} waitMs={waitMs:F1} renderMs={renderMs:F1} gpuMs={gpuMs:F1} client={clientId} worst={worstBreakdown}",
                Logs.ServerOnly, GetCkey(conn) ?? "?", report.Fps, report.P95FrameMs, report.MaxFrameMs, report.Hitches, report.RoundTripMs,
                report.Exceptions, report.GcCollections, report.HeapMb, worstPhase, report.WorstPhaseMs, report.WorstGcCollections, Mathf.Clamp01(report.InRound),
                report.MainThreadMs, report.PresentWaitMs, report.RenderThreadMs, report.GpuMs, conn.ClientId, Clip(report.WorstBreakdown, MaxBreakdownLength));
        }

        private void ProcessClientSystemReport(NetworkConnection conn, ClientSystemReport report, FishNet.Transporting.Channel channel)
        {
            Log.Information(this,
                "ClientSystem {ckey} gpu={gpu} vramMb={vramMb} api={api} cpu={cpu} cores={cores} ramMb={ramMb} os={os} " +
                "screen={width}x{height} refreshHz={refreshHz:F0} window={window} quality={quality} vsync={vsync} frameCap={frameCap} " +
                "renderScale={renderScale:F2} upscaler={upscaler} aa={antiAliasing} client={clientId}",
                Logs.ServerOnly, GetCkey(conn) ?? "?", Clip(report.Gpu, MaxSystemFieldLength), report.VramMb,
                Clip(report.GraphicsApi, MaxSystemFieldLength), Clip(report.Cpu, MaxSystemFieldLength), report.Cores, report.RamMb,
                Clip(report.Os, MaxSystemFieldLength), report.ScreenWidth, report.ScreenHeight, report.RefreshHz,
                Clip(report.WindowMode, MaxSystemFieldLength), Clip(report.Quality, MaxSystemFieldLength), report.VSyncCount,
                report.FrameCap, report.RenderScale, Clip(report.Upscaler, MaxSystemFieldLength),
                Clip(report.AntiAliasing, MaxSystemFieldLength), conn.ClientId);
        }

        /// <summary>A client-sent string, cut to what the server is willing to log.</summary>
        internal static string Clip(string value, int maxLength)
        {
            value ??= string.Empty;
            return value.Length > maxLength ? value.Substring(0, maxLength) : value;
        }
    }
}
