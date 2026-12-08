using System;
using System.Collections.Generic;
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
    /// exceptions, garbage collections, managed heap, and the player-loop phase its slowest frame spent longest in
    /// (<see cref="ClientFrameProbe"/>), and the share of the minute it spent in the round. With the first report, and
    /// again when it changes, it also sends its hardware and display settings (<see cref="ClientSystemReport"/>). The
    /// server logs one <c>ClientHealth</c> line per report and one <c>ClientSystem</c> line per system report, with the
    /// player's ckey.
    /// A player build also writes a <c>Client hitch</c> line to its own log for a frame of
    /// <see cref="ClientFrameWindow.HitchMs"/> or more, with its three slowest phases, at most one per
    /// <see cref="ClientHitchLogSeconds"/>.
    /// </summary>
    public sealed partial class PlayerSubSystem
    {
        private const float ClientHealthIntervalSeconds = 60f;

        /// <summary>How often the client checks whether it is in the round, for the report's in-round share.</summary>
        private const float InRoundSampleSeconds = 1f;
        private const float ClientHitchLogSeconds = 5f;

        /// <summary>Longest phase name the server logs; the client sends it, so the server bounds it.</summary>
        private const int MaxPhaseNameLength = 96;

        /// <summary>Longest hardware or setting name the server logs from a <see cref="ClientSystemReport"/>.</summary>
        private const int MaxSystemFieldLength = 128;

        private readonly ClientFrameWindow _clientFrames = new();
        private CancellationTokenSource _clientHealthCts;
        private float _lastClientHitchLog = -ClientHitchLogSeconds;
        private int _clientHitchesSinceLog;

        public override void OnStartClient()
        {
            base.OnStartClient();

            // The host's own client shares the server's frames, which ServerPerf already reports.
            if (IsServerInitialized)
            {
                return;
            }

            _clientFrames.Clear();
            ClientFrameProbe.Install(_clientFrames, UnityEngine.Application.isEditor ? null : LogClientHitch);
            _clientHealthCts = new CancellationTokenSource();
            ClientHealthLoop(_clientHealthCts.Token).Forget();
        }

        public override void OnStopClient()
        {
            if (_clientHealthCts != null)
            {
                ClientFrameProbe.Uninstall();
            }

            _clientHealthCts?.Cancel();
            _clientHealthCts?.Dispose();
            _clientHealthCts = null;
            base.OnStopClient();
        }

        private void LogClientHitch(float frameMs, string breakdown)
        {
            _clientHitchesSinceLog++;
            float now = Time.realtimeSinceStartup;
            if (now - _lastClientHitchLog < ClientHitchLogSeconds)
            {
                return;
            }

            Log.Warning(this, "Client hitch {frameMs:F0} ms ({hitches} hitches since the last line): {breakdown}",
                Logs.ClientOnly, frameMs, _clientHitchesSinceLog, breakdown);
            _lastClientHitchLog = now;
            _clientHitchesSinceLog = 0;
        }

        private async UniTaskVoid ClientHealthLoop(CancellationToken cancellationToken)
        {
            int exceptionsAtStart = RuntimeLogHandler.TotalExceptions;
            ClientSystemReport? lastSystem = null;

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
                    if (IsLocalPlayerInRound())
                    {
                        inRoundSamples++;
                    }
                }

                if (!ClientManager.Started || _clientFrames.Frames == 0)
                {
                    continue;
                }

                ClientSystemReport system = ClientSystemProbe.Read();
                if (lastSystem == null || !EqualityComparer<ClientSystemReport>.Default.Equals(system, lastSystem.Value))
                {
                    ClientManager.Broadcast(system);
                    lastSystem = system;
                }

                ClientFrameWindow.Summary frames = _clientFrames.Summarise();
                int exceptions = RuntimeLogHandler.TotalExceptions;
                ClientManager.Broadcast(new ClientHealthReport
                {
                    Fps = frames.Fps,
                    P95FrameMs = frames.P95Ms,
                    MaxFrameMs = frames.MaxMs,
                    RoundTripMs = (int)TimeManager.RoundTripTime,
                    Exceptions = exceptions - exceptionsAtStart,
                    Hitches = frames.Hitches,
                    GcCollections = frames.GcCollections,
                    HeapMb = Profiler.GetMonoUsedSizeLong() / (1024f * 1024f),
                    WorstPhase = frames.WorstPhase,
                    WorstPhaseMs = frames.WorstPhaseMs,
                    WorstGcCollections = frames.WorstGcCollections,
                    InRound = samples > 0 ? (float)inRoundSamples / samples : 0f,
                });

                _clientFrames.Clear();
                exceptionsAtStart = exceptions;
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
                "gc={gc} heapMb={heapMb:F0} worstPhase={worstPhase} worstPhaseMs={worstPhaseMs:F0} worstGc={worstGc} inRound={inRound:F2} client={clientId}",
                Logs.ServerOnly, GetCkey(conn) ?? "?", report.Fps, report.P95FrameMs, report.MaxFrameMs, report.Hitches, report.RoundTripMs,
                report.Exceptions, report.GcCollections, report.HeapMb, worstPhase, report.WorstPhaseMs, report.WorstGcCollections, Mathf.Clamp01(report.InRound), conn.ClientId);
        }

        private void ProcessClientSystemReport(NetworkConnection conn, ClientSystemReport report, FishNet.Transporting.Channel channel)
        {
            Log.Information(this,
                "ClientSystem {ckey} gpu={gpu} vramMb={vramMb} api={api} cpu={cpu} cores={cores} ramMb={ramMb} os={os} " +
                "screen={width}x{height} refreshHz={refreshHz:F0} window={window} quality={quality} vsync={vsync} frameCap={frameCap} " +
                "renderScale={renderScale:F2} client={clientId}",
                Logs.ServerOnly, GetCkey(conn) ?? "?", Clip(report.Gpu, MaxSystemFieldLength), report.VramMb,
                Clip(report.GraphicsApi, MaxSystemFieldLength), Clip(report.Cpu, MaxSystemFieldLength), report.Cores, report.RamMb,
                Clip(report.Os, MaxSystemFieldLength), report.ScreenWidth, report.ScreenHeight, report.RefreshHz,
                Clip(report.WindowMode, MaxSystemFieldLength), Clip(report.Quality, MaxSystemFieldLength), report.VSyncCount,
                report.FrameCap, report.RenderScale, conn.ClientId);
        }

        /// <summary>A client-sent string, cut to what the server is willing to log.</summary>
        internal static string Clip(string value, int maxLength)
        {
            value ??= string.Empty;
            return value.Length > maxLength ? value.Substring(0, maxLength) : value;
        }
    }
}
