using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using FishNet.Connection;
using SS3D.Logging;
using SS3D.Systems.PlayerControl.Messages;
using UnityEngine;
using UnityEngine.Profiling;

namespace SS3D.Systems.PlayerControl
{
    /// <summary>
    /// Every remote client reports once a minute (<see cref="ClientHealthReport"/>): frame rate, hitches, round trip,
    /// exceptions, garbage collections, managed heap, and the player-loop phase its slowest frame spent longest in
    /// (<see cref="ClientFrameProbe"/>). The server logs one <c>ClientHealth</c> line per report with the player's ckey.
    /// A player build also writes a <c>Client hitch</c> line to its own log for a frame of
    /// <see cref="ClientFrameWindow.HitchMs"/> or more, with its three slowest phases, at most one per
    /// <see cref="ClientHitchLogSeconds"/>.
    /// </summary>
    public sealed partial class PlayerSubSystem
    {
        private const float ClientHealthIntervalSeconds = 60f;
        private const float ClientHitchLogSeconds = 5f;

        /// <summary>Longest phase name the server logs; the client sends it, so the server bounds it.</summary>
        private const int MaxPhaseNameLength = 96;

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

            while (!cancellationToken.IsCancellationRequested)
            {
                if (await UniTask.Delay(TimeSpan.FromSeconds(ClientHealthIntervalSeconds), DelayType.Realtime, PlayerLoopTiming.Update, cancellationToken)
                        .SuppressCancellationThrow())
                {
                    return;
                }

                if (!ClientManager.Started || _clientFrames.Frames == 0)
                {
                    continue;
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
                });

                _clientFrames.Clear();
                exceptionsAtStart = exceptions;
            }
        }

        private void ProcessClientHealthReport(NetworkConnection conn, ClientHealthReport report, FishNet.Transporting.Channel channel)
        {
            string worstPhase = report.WorstPhase ?? string.Empty;
            if (worstPhase.Length > MaxPhaseNameLength)
            {
                worstPhase = worstPhase.Substring(0, MaxPhaseNameLength);
            }

            Log.Information(this,
                "ClientHealth {ckey} fps={fps:F1} p95Ms={p95Ms:F1} maxMs={maxMs:F0} hitches={hitches} rttMs={rttMs} exceptions={exceptions} " +
                "gc={gc} heapMb={heapMb:F0} worstPhase={worstPhase} worstPhaseMs={worstPhaseMs:F0} worstGc={worstGc} client={clientId}",
                Logs.ServerOnly, GetCkey(conn) ?? "?", report.Fps, report.P95FrameMs, report.MaxFrameMs, report.Hitches, report.RoundTripMs,
                report.Exceptions, report.GcCollections, report.HeapMb, worstPhase, report.WorstPhaseMs, report.WorstGcCollections, conn.ClientId);
        }
    }
}
